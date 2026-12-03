import type { Environment } from '../config/environments';
import { solidPng } from '../data/images';
import type { SyntheticBusinessOwner } from '../fixtures/dataFactory';
import { expect, test, type APIRequest, type APIRequestContext, type APIResponse } from '../fixtures/test';

type PromotionStatus = 'ACTIVE' | 'ENDED' | 'DELETED';

type OwnPromotion = {
  id: string;
  title: string;
  description: string;
  imageUrl: string | null;
  expiresAt: string;
  status: PromotionStatus;
  viewCount: number;
  createdAt: string;
  updatedAt: string;
  /** Spec 16: an administrator edited it since the owner's last edit. */
  lastEditedByAdmin: boolean;
  /** Spec 21: how often a member may redeem it; NONE unless the owner sets a limit. */
  redemptionLimit: 'NONE' | 'ONCE_PER_DAY' | 'ONCE_PER_PROMOTION';
};

type UploadTicket = { uploadUrl: string; fields: Record<string, string>; expiresAt: string };

type UploadFile = { name: string; mimeType: string; buffer: Buffer };

const promotionPath = 'v1/businesses/me/promotion';
const dayMs = 24 * 60 * 60_000;

async function contentOf<T>(response: APIResponse): Promise<T> {
  return ((await response.json()) as { content: T }).content;
}

async function errorOf(response: APIResponse, status: number, code: string): Promise<void> {
  expect(response.status()).toBe(status);
  expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code })] });
}

function promotionRequest(title: string, daysAhead = 30) {
  return {
    title,
    description: 'Mostrando la credencial del club en la caja. No acumulable con otras promociones.',
    expiresAt: new Date(Date.now() + daysAhead * dayMs).toISOString(),
  };
}

async function publish(owner: SyntheticBusinessOwner, title: string): Promise<OwnPromotion> {
  const response = await owner.request.post(promotionPath, { data: promotionRequest(title) });
  expect(response.status(), 'POST /businesses/me/promotion').toBe(201);
  return contentOf<OwnPromotion>(response);
}

async function ticket(owner: SyntheticBusinessOwner): Promise<UploadTicket> {
  const response = await owner.request.post(`${promotionPath}/image-uploads`);
  expect(response.status(), 'POST /businesses/me/promotion/image-uploads').toBe(201);
  return contentOf<UploadTicket>(response);
}

/**
 * Uploads like the browser does: a multipart POST of the ticket's fields plus `file` to `uploadUrl`. Locally that is the
 * API's own `/api/dev/media/upload` (DEC-010, the owner's token); elsewhere it is Cloudinary, which gets no club headers.
 */
async function upload(
  requests: APIRequest,
  env: Environment,
  owner: SyntheticBusinessOwner,
  { uploadUrl, fields }: UploadTicket,
  file: UploadFile,
): Promise<APIResponse> {
  const multipart = { ...fields, file };
  if (uploadUrl.startsWith('/')) {
    return owner.request.post(new URL(uploadUrl, env.web).toString(), { multipart });
  }
  const storage = await requests.newContext();
  try {
    const response = await storage.post(uploadUrl, { multipart });
    await response.body();
    return response;
  } finally {
    await storage.dispose();
  }
}

/** The image's delivery URL (local: `/api/dev/media/...` on the web origin, anonymous; elsewhere Cloudinary). */
async function fetchImage(requests: APIRequest, env: Environment, imageUrl: string) {
  const delivery = await requests.newContext();
  try {
    const response = await delivery.get(new URL(imageUrl, env.web).toString());
    return { status: response.status(), headers: response.headers() };
  } finally {
    await delivery.dispose();
  }
}

function confirmImage(owner: APIRequestContext, storageId: string): Promise<APIResponse> {
  return owner.put(`${promotionPath}/image`, { data: { storageId } });
}

// Spec 14 (promotion publishing): one throwaway business owner per test (complimentary BUSINESS access from the admin
// account and a registered business, dataFactory.businessOwner), so it runs on local and n2a. Never in prod.
test.describe('promotions API', () => {
  test('answers 401 without a token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    await errorOf(await request.get(promotionPath), 401, 'unauthorized');
  });

  test('publishing needs a token', { tag: ['@regression', '@backend'] }, async ({ request }) => {
    await errorOf(await request.post(promotionPath, { data: promotionRequest('Auto') }), 401, 'unauthorized');
  });

  test(
    'publishes one active promotion per business, edits it, deletes it and publishes again',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ adminRequest, dataFactory }) => {
      const owner = await dataFactory.businessOwner(adminRequest);
      await errorOf(await owner.request.get(promotionPath), 404, 'promotion_not_found');

      const invalid = await owner.request.post(promotionPath, {
        data: { title: 'A', description: 'x'.repeat(1001), expiresAt: new Date(Date.now() - dayMs).toISOString() },
      });
      expect(invalid.status()).toBe(400);
      const fields = ((await invalid.json()) as { errors: { field: string | null }[] }).errors.map((e) => e.field);
      expect(fields).toEqual(expect.arrayContaining(['title', 'description', 'expiresAt']));
      const tooFar = await owner.request.post(promotionPath, { data: promotionRequest('Auto lejana', 400) });
      expect(tooFar.status()).toBe(400);

      const request = promotionRequest('20% en toda la compra');
      const created = await owner.request.post(promotionPath, { data: request });
      expect(created.status()).toBe(201);
      expect(created.headers()['location']).toMatch(/\/api\/v1\/businesses\/me\/promotion$/);
      const promotion = await contentOf<OwnPromotion>(created);
      expect(promotion).toEqual({
        id: expect.any(String),
        title: request.title,
        description: request.description,
        imageUrl: null,
        expiresAt: expect.any(String),
        status: 'ACTIVE',
        viewCount: 0,
        lastEditedByAdmin: false,
        redemptionLimit: 'NONE',
        createdAt: expect.any(String),
        updatedAt: expect.any(String),
      });
      expect(Date.parse(promotion.expiresAt)).toBe(Date.parse(request.expiresAt));

      // DEC-001: one active promotion per business, on every plan.
      await errorOf(
        await owner.request.post(promotionPath, { data: promotionRequest('Otra promoción') }),
        409,
        'promotion_already_active',
      );
      expect(await contentOf<OwnPromotion>(await owner.request.get(promotionPath))).toMatchObject({
        id: promotion.id,
        title: request.title,
        status: 'ACTIVE',
      });

      const edited = await owner.request.put(promotionPath, { data: { ...request, title: '25% en toda la compra' } });
      expect(edited.status()).toBe(200);
      expect(await contentOf(edited)).toMatchObject({ id: promotion.id, title: '25% en toda la compra' });
      const invalidEdit = await owner.request.put(promotionPath, { data: { ...request, title: '' } });
      expect(invalidEdit.status()).toBe(400);

      expect((await owner.request.delete(promotionPath)).status()).toBe(204);
      await errorOf(await owner.request.get(promotionPath), 404, 'promotion_not_found');
      await errorOf(await owner.request.put(promotionPath, { data: request }), 404, 'promotion_not_found');
      await errorOf(await owner.request.delete(promotionPath), 404, 'promotion_not_found');

      const again = await publish(owner, 'Nueva promoción');
      expect(again.id).not.toBe(promotion.id);
    },
  );

  test(
    'attaches an uploaded 16:9 image, refuses a wrong ratio and a used or unknown ticket',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, env, playwright }) => {
      const owner = await dataFactory.businessOwner(adminRequest);
      await errorOf(await owner.request.post(`${promotionPath}/image-uploads`), 404, 'promotion_not_found');
      const promotion = await publish(owner, 'Promoción con foto');
      const local = env.name === 'local';
      const png = (name: string, width: number, height: number): UploadFile => ({
        name,
        mimeType: 'image/png',
        buffer: solidPng(width, height),
      });

      const first = await ticket(owner);
      const storageId = first.fields['public_id'] ?? '';
      expect(storageId).toContain(`/promotions/${promotion.id}-`);
      expect(Date.parse(first.expiresAt)).toBeGreaterThan(Date.now());
      if (local) {
        expect(first.uploadUrl).toBe('/api/dev/media/upload');
        const forged = await upload(
          playwright.request,
          env,
          owner,
          { ...first, fields: { ...first.fields, signature: 'x' } },
          png('promo.png', 1600, 900),
        );
        await errorOf(forged, 404, 'upload_ticket_not_found');
        const notAnImage = { name: 'promo.png', mimeType: 'image/png', buffer: Buffer.from('not an image') };
        await errorOf(await upload(playwright.request, env, owner, first, notAnImage), 400, 'invalid_image');
      }
      const uploaded = await upload(playwright.request, env, owner, first, png('promo.png', 1600, 900));
      expect(uploaded.status()).toBe(200);
      expect(await uploaded.json()).toMatchObject({ public_id: storageId, width: 1600, height: 900 });

      await errorOf(await confirmImage(owner.request, `${storageId}-unknown`), 400, 'invalid_image');
      const confirmed = await confirmImage(owner.request, storageId);
      expect(confirmed.status()).toBe(200);
      const { imageUrl } = await contentOf<{ imageUrl: string }>(confirmed);
      expect(imageUrl).toContain(storageId);
      expect((await contentOf<OwnPromotion>(await owner.request.get(promotionPath))).imageUrl).toBe(imageUrl);
      const image = await fetchImage(playwright.request, env, imageUrl);
      expect(image.status).toBe(200);
      expect(image.headers['content-type']).toMatch(/^image\//);
      if (local) {
        expect(image.headers['x-content-type-options']).toBe('nosniff');
      }
      // Single use.
      await errorOf(await confirmImage(owner.request, storageId), 400, 'invalid_image');

      const square = await ticket(owner);
      expect((await upload(playwright.request, env, owner, square, png('square.png', 1000, 1000))).status()).toBe(200);
      await errorOf(await confirmImage(owner.request, square.fields['public_id'] ?? ''), 400, 'invalid_image');
      const narrow = await ticket(owner);
      expect((await upload(playwright.request, env, owner, narrow, png('narrow.png', 640, 360))).status()).toBe(200);
      await errorOf(await confirmImage(owner.request, narrow.fields['public_id'] ?? ''), 400, 'invalid_image');
      expect((await contentOf<OwnPromotion>(await owner.request.get(promotionPath))).imageUrl).toBe(imageUrl);

      const replacement = await ticket(owner);
      expect((await upload(playwright.request, env, owner, replacement, png('new.png', 1280, 720))).status()).toBe(200);
      const replaced = await confirmImage(owner.request, replacement.fields['public_id'] ?? '');
      expect(replaced.status()).toBe(200);
      expect((await contentOf<{ imageUrl: string }>(replaced)).imageUrl).not.toBe(imageUrl);
      if (local) {
        // The rejected and the replaced images are deleted (a CDN may still cache them elsewhere).
        expect((await fetchImage(playwright.request, env, imageUrl)).status).toBe(404);
        const rejectedUrl = new URL(`/api/dev/media/${square.fields['public_id'] ?? ''}`, env.web).toString();
        expect((await fetchImage(playwright.request, env, rejectedUrl)).status).toBe(404);
      }
    },
  );

  test(
    'needs a business plan and a registered business',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory }) => {
      const member = await dataFactory.member();
      const publishAs = () => member.request.post(promotionPath, { data: promotionRequest('Auto sin plan') });

      await errorOf(await publishAs(), 403, 'subscription_required');
      await errorOf(await member.request.get(promotionPath), 403, 'subscription_required');
      await dataFactory.complimentary(adminRequest, member, 'CUSTOMER');
      await errorOf(await publishAs(), 403, 'business_plan_required');
      expect((await adminRequest.delete(`v1/admin/members/${member.id}/complimentary`)).status()).toBe(204);
      await dataFactory.complimentary(adminRequest, member, 'BUSINESS');
      await errorOf(await publishAs(), 404, 'business_not_found');
      await errorOf(await member.request.get(promotionPath), 404, 'business_not_found');
    },
  );
});
