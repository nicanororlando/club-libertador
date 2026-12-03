import type { SyntheticBusinessOwner } from '../fixtures/dataFactory';
import { expect, test, type APIRequestContext, type APIResponse } from '../fixtures/test';

type AdminBusiness = {
  id: string;
  name: string;
  categoryId: string;
  categoryName: string;
  address: string;
  phone: string;
  hours: Record<string, string>;
  status: 'ACTIVE' | 'SUSPENDED';
  visible: boolean;
  createdAt: string;
  updatedAt: string;
  ownerMemberId: string;
  ownerBusinessPlanUntil: string | null;
  suspendedReason: string | null;
  suspendedAt: string | null;
};

type AdminPromotion = {
  id: string;
  title: string;
  description: string;
  imageUrl: string | null;
  expiresAt: string;
  status: 'ACTIVE' | 'ENDED' | 'DELETED';
  viewCount: number;
  createdAt: string;
  updatedAt: string;
  lastEditedByAdmin: boolean;
  businessId: string;
  businessName: string;
  redemptionLimit: 'NONE' | 'ONCE_PER_DAY' | 'ONCE_PER_PROMOTION';
};

type Listed<T> = { items: T[]; total: number };

const businessesPath = 'v1/admin/businesses';
const promotionsPath = 'v1/admin/promotions';
const statsPath = 'v1/admin/stats/catalog';
const feedPath = 'v1/promotions';
const ownPromotionPath = 'v1/businesses/me/promotion';
const dayMs = 24 * 60 * 60_000;
// The owner's entitlement reaches the promotion a few seconds later (members events through the outbox).
const visibility = { timeout: 30_000 };

async function contentOf<T>(response: APIResponse): Promise<T> {
  return ((await response.json()) as { content: T }).content;
}

async function errorOf(response: APIResponse, status: number, code: string): Promise<void> {
  expect(response.status()).toBe(status);
  expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code })] });
}

async function listed<T>(response: APIResponse): Promise<Listed<T>> {
  expect(response.status()).toBe(200);
  const body = (await response.json()) as { content: T[]; metadata: { pagination: { total: number } } };
  return { items: body.content, total: body.metadata.pagination.total };
}

function promotionBody(title: string) {
  return {
    title,
    description: 'Mostrando la credencial del club en la caja. Publicada por la administración.',
    expiresAt: new Date(Date.now() + 30 * dayMs).toISOString(),
  };
}

async function publishAsOwner(owner: SyntheticBusinessOwner, title: string): Promise<string> {
  const response = await owner.request.post(ownPromotionPath, { data: promotionBody(title) });
  expect(response.status(), 'POST /businesses/me/promotion').toBe(201);
  return (await contentOf<{ id: string }>(response)).id;
}

/** The status of a member's GET of the promotion's detail (200 visible, 404 hidden). */
async function memberSees(member: APIRequestContext, promotionId: string): Promise<number> {
  return (await member.get(`${feedPath}/${promotionId}`)).status();
}

function suspend(admin: APIRequestContext, businessId: string, reason: string): Promise<APIResponse> {
  return admin.post(`${businessesPath}/${businessId}/suspend`, { data: { reason } });
}

// Spec 16 (admin catalog moderation): the admin account on throwaway business owners (dataFactory.businessOwner), so it
// runs on local and n2a; never in prod (no admin there). Every admin write is also audited (opaque ids only), which the
// club-api integration tests assert; here the responses must carry ids, never the owner's personal data.
test.describe('admin catalog API', () => {
  test('answers 401 without a token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    for (const path of [businessesPath, promotionsPath, statsPath]) {
      await errorOf(await request.get(path), 401, 'unauthorized');
    }
  });

  test(
    'answers 403 to a member who is not an admin',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ memberRequest }) => {
      for (const path of [businessesPath, promotionsPath, statsPath, `${businessesPath}/auto-missing`]) {
        const response = await memberRequest.get(path);
        expect(response.status(), path).toBe(403);
        expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'admin_required' })] });
      }
    },
  );

  test(
    'validates the lists and answers 404 for unknown ids',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest }) => {
      for (const path of [businessesPath, promotionsPath]) {
        expect((await adminRequest.get(path, { params: { limit: 101 } })).status(), `${path}?limit=101`).toBe(400);
        expect((await adminRequest.get(path, { params: { offset: -1 } })).status(), `${path}?offset=-1`).toBe(400);
      }
      await errorOf(await adminRequest.get(`${businessesPath}/auto-missing`), 404, 'business_not_found');
      await errorOf(await suspend(adminRequest, 'auto-missing', 'Auto'), 404, 'business_not_found');
      await errorOf(await adminRequest.post(`${businessesPath}/auto-missing/activate`), 404, 'business_not_found');
      await errorOf(await adminRequest.get(`${promotionsPath}/auto-missing`), 404, 'promotion_not_found');
      await errorOf(await adminRequest.delete(`${promotionsPath}/auto-missing`), 404, 'promotion_not_found');
      await errorOf(
        await adminRequest.post(promotionsPath, { data: { ...promotionBody('Auto'), businessId: 'auto-missing' } }),
        404,
        'business_not_found',
      );
    },
  );

  test('reports the catalog stats', { tag: ['@regression', '@backend'] }, async ({ adminRequest }) => {
    const response = await adminRequest.get(statsPath);

    expect(response.status()).toBe(200);
    const stats = await contentOf<Record<string, number>>(response);
    expect(stats).toEqual({
      totalBusinesses: expect.any(Number),
      visibleBusinesses: expect.any(Number),
      suspendedBusinesses: expect.any(Number),
      visiblePromotions: expect.any(Number),
    });
    expect(stats['visibleBusinesses']).toBeLessThanOrEqual(stats['totalBusinesses'] ?? 0);
    expect(stats['suspendedBusinesses']).toBeLessThanOrEqual(stats['totalBusinesses'] ?? 0);
  });

  test(
    'suspending a business hides its promotion from the feed until it is activated',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ adminRequest, dataFactory, memberRequest }) => {
      const owner = await dataFactory.businessOwner(adminRequest);
      const token = owner.displayName.slice('Auto '.length);
      const promotionId = await publishAsOwner(owner, `Moderación ${token}`);
      const businessPath = `${businessesPath}/${owner.business.id}`;
      await expect.poll(() => memberSees(memberRequest, promotionId), visibility).toBe(200);

      const detail = await adminRequest.get(businessPath);
      expect(detail.status()).toBe(200);
      // Exactly the documented fields: ids for the owner, never their email or name.
      expect(await contentOf<AdminBusiness>(detail)).toEqual({
        id: owner.business.id,
        name: owner.business.name,
        categoryId: owner.business.categoryId,
        categoryName: owner.business.categoryName,
        address: expect.any(String),
        phone: expect.any(String),
        hours: expect.any(Object),
        status: 'ACTIVE',
        visible: true,
        createdAt: expect.any(String),
        updatedAt: expect.any(String),
        ownerMemberId: owner.id,
        ownerBusinessPlanUntil: expect.any(String),
        suspendedReason: null,
        suspendedAt: null,
      });
      const byName = await listed<AdminBusiness>(
        await adminRequest.get(businessesPath, { params: { q: owner.business.name } }),
      );
      expect(byName.items.map((business) => business.id)).toEqual([owner.business.id]);

      const blank = await suspend(adminRequest, owner.business.id, '   ');
      expect(blank.status()).toBe(400);
      expect(await blank.json()).toEqual({
        errors: [expect.objectContaining({ code: 'invalid_field', field: 'reason' })],
      });
      expect((await suspend(adminRequest, owner.business.id, 'x'.repeat(201))).status()).toBe(400);
      // An owner can't moderate (or later reactivate) their own business.
      await errorOf(await suspend(owner.request, owner.business.id, 'Auto'), 403, 'admin_required');

      const suspended = await suspend(adminRequest, owner.business.id, 'Auto: incumple las condiciones del club');
      expect(suspended.status()).toBe(200);
      expect(await contentOf<AdminBusiness>(suspended)).toMatchObject({
        id: owner.business.id,
        status: 'SUSPENDED',
        visible: false,
        suspendedReason: 'Auto: incumple las condiciones del club',
        suspendedAt: expect.any(String),
      });
      await errorOf(await suspend(adminRequest, owner.business.id, 'Otra vez'), 409, 'business_already_suspended');

      // Hidden at once, for members and for the search.
      await errorOf(await memberRequest.get(`${feedPath}/${promotionId}`), 404, 'promotion_not_found');
      expect((await listed(await memberRequest.get(feedPath, { params: { q: token } }))).total).toBe(0);
      const suspendedOnes = await listed<AdminBusiness>(
        await adminRequest.get(businessesPath, { params: { q: owner.business.name, status: 'SUSPENDED' } }),
      );
      expect(suspendedOnes.items.map((business) => business.id)).toEqual([owner.business.id]);
      // The owner can't publish or edit while suspended.
      await errorOf(
        await owner.request.put(ownPromotionPath, { data: promotionBody(`Editada ${token}`) }),
        409,
        'business_suspended',
      );

      const activated = await adminRequest.post(`${businessPath}/activate`);
      expect(activated.status()).toBe(200);
      expect(await contentOf<AdminBusiness>(activated)).toMatchObject({
        status: 'ACTIVE',
        visible: true,
        suspendedReason: null,
        suspendedAt: null,
      });
      await errorOf(await adminRequest.post(`${businessPath}/activate`), 409, 'business_already_active');

      await expect.poll(() => memberSees(memberRequest, promotionId), visibility).toBe(200);
      const restored = await listed<Record<string, unknown>>(
        await memberRequest.get(feedPath, { params: { q: token } }),
      );
      expect(restored.items.map((item) => item['id'])).toEqual([promotionId]);
      // Members never see moderation data.
      expect(Object.keys(restored.items[0] ?? {}).filter((key) => /suspend|owner|lastEdited/i.test(key))).toEqual([]);
    },
  );

  test(
    'creates a promotion on behalf of a business, one active at a time',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, memberRequest }) => {
      const owner = await dataFactory.businessOwner(adminRequest);
      const token = owner.displayName.slice('Auto '.length);
      const businessId = owner.business.id;

      const invalid = await adminRequest.post(promotionsPath, {
        data: { businessId, title: '', description: 'x'.repeat(1001), expiresAt: new Date(0).toISOString() },
      });
      expect(invalid.status()).toBe(400);
      await errorOf(
        await owner.request.post(promotionsPath, { data: { ...promotionBody('Auto'), businessId } }),
        403,
        'admin_required',
      );

      const body = { ...promotionBody(`De la administración ${token}`), businessId };
      const created = await adminRequest.post(promotionsPath, { data: body });
      expect(created.status()).toBe(201);
      const promotion = await contentOf<AdminPromotion>(created);
      expect(promotion).toEqual({
        id: expect.any(String),
        title: body.title,
        description: body.description,
        imageUrl: null,
        expiresAt: expect.any(String),
        status: 'ACTIVE',
        viewCount: 0,
        createdAt: expect.any(String),
        updatedAt: expect.any(String),
        lastEditedByAdmin: true,
        businessId,
        businessName: owner.business.name,
        redemptionLimit: 'NONE',
      });
      expect(created.headers()['location']).toMatch(new RegExp(`/api/v1/admin/promotions/${promotion.id}$`));
      expect(
        await contentOf<AdminPromotion>(await adminRequest.get(`${promotionsPath}/${promotion.id}`)),
      ).toMatchObject({ id: promotion.id, businessId });

      // DEC-001: one active promotion per business, whoever publishes it.
      await errorOf(await adminRequest.post(promotionsPath, { data: body }), 409, 'promotion_already_active');
      await errorOf(
        await owner.request.post(ownPromotionPath, { data: promotionBody('Otra') }),
        409,
        'promotion_already_active',
      );
      expect(await contentOf(await owner.request.get(ownPromotionPath))).toMatchObject({
        id: promotion.id,
        lastEditedByAdmin: true,
      });
      const ofBusiness = await listed<AdminPromotion>(
        await adminRequest.get(promotionsPath, { params: { businessId, status: 'ACTIVE' } }),
      );
      expect(ofBusiness.items.map((item) => item.id)).toEqual([promotion.id]);
      await expect.poll(() => memberSees(memberRequest, promotion.id), visibility).toBe(200);

      // The owner's own edit clears the admin mark; an admin edit sets it again.
      const ownEdit = await owner.request.put(ownPromotionPath, { data: promotionBody(`Del dueño ${token}`) });
      expect(ownEdit.status()).toBe(200);
      expect(await contentOf(ownEdit)).toMatchObject({ lastEditedByAdmin: false });
      const adminEdit = await adminRequest.put(`${promotionsPath}/${promotion.id}`, {
        data: promotionBody(`Corregida ${token}`),
      });
      expect(adminEdit.status()).toBe(200);
      expect(await contentOf(adminEdit)).toMatchObject({ title: `Corregida ${token}`, lastEditedByAdmin: true });

      expect((await adminRequest.delete(`${promotionsPath}/${promotion.id}`)).status()).toBe(204);
      await errorOf(await adminRequest.get(`${promotionsPath}/${promotion.id}`), 404, 'promotion_not_found');
      await errorOf(await adminRequest.delete(`${promotionsPath}/${promotion.id}`), 404, 'promotion_not_found');
      await errorOf(await memberRequest.get(`${feedPath}/${promotion.id}`), 404, 'promotion_not_found');

      // A suspended business gets no promotion, not even from an admin.
      expect((await suspend(adminRequest, businessId, 'Auto: revisión')).status()).toBe(200);
      await errorOf(await adminRequest.post(promotionsPath, { data: body }), 409, 'business_suspended');
      expect((await adminRequest.post(`${businessesPath}/${businessId}/activate`)).status()).toBe(200);
    },
  );
});
