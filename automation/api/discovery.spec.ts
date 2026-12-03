import { throwawayBusinessPrefix, type SyntheticBusinessOwner } from '../fixtures/dataFactory';
import { expect, test, type APIRequestContext, type APIResponse } from '../fixtures/test';

type PromotionSummary = {
  id: string;
  title: string;
  description: string;
  imageUrl: string | null;
  businessId: string;
  businessName: string;
  categoryId: string;
  categoryName: string;
  expiresAt: string;
};

type PromotionDetail = PromotionSummary & {
  businessAddress: string;
  businessPhone: string;
  businessHours: Record<string, string>;
  viewCount: number;
};

type Pagination = { offset: number; limit: number; total: number };

type Page = { items: PromotionSummary[]; pagination: Pagination };

const feedPath = 'v1/promotions';
// The owner's entitlement reaches the promotion a few seconds later (members events through the outbox).
const visibility = { timeout: 30_000 };
const settled = { timeout: 15_000 };

async function contentOf<T>(response: APIResponse): Promise<T> {
  return ((await response.json()) as { content: T }).content;
}

async function errorOf(response: APIResponse, status: number, code: string): Promise<void> {
  expect(response.status()).toBe(status);
  expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code })] });
}

async function feed(request: APIRequestContext, params: Record<string, string | number> = {}): Promise<Page> {
  const response = await request.get(feedPath, { params });
  expect(response.status(), `GET /promotions ${JSON.stringify(params)}`).toBe(200);
  expect(response.headers()['cache-control']).toContain('no-store');
  const body = (await response.json()) as { content: PromotionSummary[]; metadata: { pagination: Pagination } };
  return { items: body.content, pagination: body.metadata.pagination };
}

/** What the search ignores: case and accents ("Panadería" → "panaderia"). */
function searchKey(text: string): string {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();
}

function ids(page: Page): string[] {
  return page.items.map((item) => item.id);
}

async function publish(owner: SyntheticBusinessOwner, title: string): Promise<string> {
  const response = await owner.request.post('v1/businesses/me/promotion', {
    data: {
      title,
      description: 'Mostrando la credencial del club. '.repeat(8).trim(),
      expiresAt: new Date(Date.now() + 30 * 24 * 60 * 60_000).toISOString(),
    },
  });
  expect(response.status(), 'POST /businesses/me/promotion').toBe(201);
  return (await contentOf<{ id: string }>(response)).id;
}

// Spec 15 (promotion discovery). The feed checks read whatever promotions the environment has (the seed locally and on
// n2a) as the automation member, who is entitled; the detail counts a view, so it only runs on a throwaway business.
test.describe('promotion discovery API', () => {
  test('answers 401 without a token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    await errorOf(await request.get(feedPath), 401, 'unauthorized');
    await errorOf(await request.get(`${feedPath}/auto-missing`), 401, 'unauthorized');
  });

  test(
    'pages through the visible promotions',
    { tag: ['@smoke', '@regression', '@readonly', '@backend'] },
    async ({ memberRequest }) => {
      const all = await feed(memberRequest, { limit: 50 });
      expect(all.pagination).toEqual({ offset: 0, limit: 50, total: expect.any(Number) });
      test.skip(all.pagination.total < 3, 'Paging needs at least 3 visible promotions (seed data)');
      for (const item of all.items) {
        expect(item).toEqual({
          id: expect.any(String),
          title: expect.any(String),
          description: expect.any(String),
          imageUrl: item.imageUrl === null ? null : expect.any(String),
          businessId: expect.any(String),
          businessName: expect.any(String),
          categoryId: expect.any(String),
          categoryName: expect.any(String),
          expiresAt: expect.any(String),
        });
        expect(item.description.length).toBeLessThanOrEqual(160);
        expect(Date.parse(item.expiresAt)).toBeGreaterThan(Date.now());
      }

      // Newest first, stable across pages; retried because other tests may publish or delete meanwhile.
      await expect(async () => {
        const whole = await feed(memberRequest, { limit: 50 });
        const first = await feed(memberRequest, { limit: 2 });
        const second = await feed(memberRequest, { offset: 2, limit: 2 });
        expect(first.pagination).toEqual({ offset: 0, limit: 2, total: whole.pagination.total });
        expect(second.pagination).toEqual({ offset: 2, limit: 2, total: whole.pagination.total });
        expect(ids(first)).toHaveLength(2);
        expect([...ids(first), ...ids(second)]).toEqual(ids(whole).slice(0, 2 + ids(second).length));
      }).toPass(settled);
      expect((await feed(memberRequest)).pagination.limit).toBe(20);
    },
  );

  test(
    'filters by category and searches ignoring case and accents',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ memberRequest }) => {
      // The environment's own promotions, not the throwaway ones other tests publish and delete meanwhile.
      const all = await feed(memberRequest, { limit: 50 });
      const stable = all.items.filter((item) => !item.businessName.startsWith(throwawayBusinessPrefix));
      const target = stable.find((item) => searchKey(item.businessName) !== item.businessName) ?? stable[0];
      test.skip(!target, 'No visible promotions in this environment');
      if (!target) {
        return;
      }

      await expect(async () => {
        const whole = await feed(memberRequest, { limit: 50 });
        const category = await feed(memberRequest, { categoryId: target.categoryId, limit: 50 });
        expect(ids(category)).toContain(target.id);
        expect(category.items.every((item) => item.categoryId === target.categoryId)).toBe(true);
        expect(category.pagination.total).toBeLessThanOrEqual(whole.pagination.total);
      }).toPass(settled);
      expect((await feed(memberRequest, { categoryId: 'auto-missing' })).pagination.total).toBe(0);

      const byName = await feed(memberRequest, { q: `  ${searchKey(target.businessName).toUpperCase()}  `, limit: 50 });
      expect(ids(byName)).toContain(target.id);
      const byTitle = await feed(memberRequest, { q: searchKey(target.title), limit: 50 });
      expect(ids(byTitle)).toContain(target.id);
      expect((await feed(memberRequest, { q: 'auto-zzz-sin-resultados' })).pagination.total).toBe(0);
      // The search text is escaped: regex syntax matches literally and never errors or hangs.
      expect((await feed(memberRequest, { q: '(a+)+$' })).pagination.total).toBe(0);
      expect((await feed(memberRequest, { q: '.*' })).pagination.total).toBe(0);
    },
  );

  test(
    'validates the paging and filters',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ memberRequest }) => {
      const invalid: Record<string, string | number>[] = [
        { limit: 51 },
        { limit: 0 },
        { offset: -1 },
        { q: 'x'.repeat(101) },
      ];
      for (const params of invalid) {
        const response = await memberRequest.get(feedPath, { params });
        expect(response.status(), JSON.stringify(params)).toBe(400);
        expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: expect.any(String) })] });
      }
      await errorOf(await memberRequest.get(`${feedPath}/auto-missing`), 404, 'promotion_not_found');
    },
  );

  test(
    'refuses a member without a plan',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, memberRequest }) => {
      const [visible] = (await feed(memberRequest)).items;
      const member = await dataFactory.member();

      await errorOf(await member.request.get(feedPath), 403, 'subscription_required');
      await errorOf(
        await member.request.get(`${feedPath}/${visible?.id ?? 'auto-missing'}`),
        403,
        'subscription_required',
      );
    },
  );

  test(
    'shows a new promotion in the feed and its detail, counting each view, until it is deleted',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ adminRequest, dataFactory, memberRequest }) => {
      const owner = await dataFactory.businessOwner(adminRequest);
      const token = owner.displayName.slice('Auto '.length);
      const id = await publish(owner, `Café de cortesía ${token}`);
      const detailPath = `${feedPath}/${id}`;

      // Visible once the owner's BUSINESS access reaches catalog.
      await expect.poll(async () => (await memberRequest.get(detailPath)).status(), visibility).toBe(200);
      const detail = await contentOf<PromotionDetail>(await memberRequest.get(detailPath));
      expect(detail).toMatchObject({
        id,
        title: `Café de cortesía ${token}`,
        businessId: owner.business.id,
        businessName: owner.business.name,
        categoryId: owner.business.categoryId,
        categoryName: owner.business.categoryName,
        businessAddress: 'Av. San Martín 123, Libertador San Martín',
        businessPhone: '+54 343 491-0000',
        businessHours: { MONDAY: '8 a 13 y 16 a 20', SATURDAY: '8 a 13' },
        imageUrl: null,
      });
      expect(detail.description.length).toBeGreaterThan(160);
      const again = await contentOf<PromotionDetail>(await memberRequest.get(detailPath));
      expect(again.viewCount).toBe(detail.viewCount + 1);
      const own = await contentOf<{ viewCount: number }>(await owner.request.get('v1/businesses/me/promotion'));
      expect(own.viewCount).toBe(again.viewCount);

      const byTitle = await feed(memberRequest, { q: `cafe de CORTESIA ${token}` });
      expect(ids(byTitle)).toEqual([id]);
      expect(byTitle.items[0]?.description.length).toBe(160);
      const byBusiness = await feed(memberRequest, { q: searchKey(owner.business.name) });
      expect(ids(byBusiness)).toEqual([id]);
      const category = await feed(memberRequest, { categoryId: owner.business.categoryId, limit: 50 });
      expect(ids(category)).toContain(id);
      // The owner (BUSINESS plan) browses too.
      expect(ids(await feed(owner.request, { q: token }))).toEqual([id]);

      expect((await owner.request.delete('v1/businesses/me/promotion')).status()).toBe(204);
      await errorOf(await memberRequest.get(detailPath), 404, 'promotion_not_found');
      expect((await feed(memberRequest, { q: token })).pagination.total).toBe(0);
    },
  );
});
