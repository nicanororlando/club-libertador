import type { SyntheticMember } from '../fixtures/dataFactory';
import { expect, test, type APIRequestContext, type APIResponse } from '../fixtures/test';

type Business = {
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
};

type Category = { id: string; name: string };

// The owner's entitlement reaches catalog a few seconds later (members events through the outbox).
const entitlementUpdate = { timeout: 30_000 };

async function contentOf<T>(response: APIResponse): Promise<T> {
  return ((await response.json()) as { content: T }).content;
}

async function errorOf(response: APIResponse, status: number, code: string): Promise<void> {
  expect(response.status()).toBe(status);
  expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code })] });
}

async function grant(admin: APIRequestContext, member: SyntheticMember, plan: 'CUSTOMER' | 'BUSINESS'): Promise<void> {
  const response = await admin.post(`v1/admin/members/${member.id}/complimentary`, { data: { months: 1, plan } });
  expect(response.status(), `complimentary ${plan}`).toBe(200);
}

async function endGrant(admin: APIRequestContext, member: SyntheticMember): Promise<void> {
  expect((await admin.delete(`v1/admin/members/${member.id}/complimentary`)).status()).toBe(204);
}

// The 201 answer carries the timestamps with the server clock's precision, reads carry MongoDB's milliseconds.
function withMilliseconds(business: Business): Business {
  const toMs = (timestamp: string) => new Date(timestamp).toISOString();
  return { ...business, createdAt: toMs(business.createdAt), updatedAt: toMs(business.updatedAt) };
}

function profile(name: string, categoryId: string) {
  return {
    name,
    categoryId,
    address: 'Av. San Martín 123, Libertador San Martín',
    phone: '+54 343 491-0000',
    hours: { MONDAY: '8 a 13 y 16 a 20', SATURDAY: '8 a 13' },
  };
}

// Spec 13 (business profile): a throwaway member gets its plan as complimentary access from the admin account (spec 11),
// so it runs on local and n2a without Mercado Pago. Never in prod.
test.describe('businesses API', () => {
  test('answers 401 without a token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    await errorOf(await request.get('v1/businesses/me'), 401, 'unauthorized');
  });

  test('the registration needs a token', { tag: ['@regression', '@backend'] }, async ({ request }) => {
    await errorOf(await request.post('v1/businesses', { data: profile('Auto', 'auto') }), 401, 'unauthorized');
  });

  test(
    'registers one business per owner with a business plan, edits it and hides it without the plan',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ adminRequest, dataFactory }) => {
      const member = await dataFactory.member();
      const owner = member.request;
      const [category] = await contentOf<Category[]>(await owner.get('v1/categories'));
      expect(category, 'a category (local seed)').toBeDefined();
      const request = profile(`Auto ${member.displayName}`, category?.id ?? '');

      await errorOf(await owner.post('v1/businesses', { data: request }), 403, 'subscription_required');
      await errorOf(await owner.get('v1/businesses/me'), 404, 'business_not_found');
      await grant(adminRequest, member, 'CUSTOMER');
      await errorOf(await owner.post('v1/businesses', { data: request }), 403, 'business_plan_required');
      await endGrant(adminRequest, member);
      await grant(adminRequest, member, 'BUSINESS');

      const unknownCategory = await owner.post('v1/businesses', { data: { ...request, categoryId: 'auto-missing' } });
      expect(unknownCategory.status()).toBe(400);
      expect(await unknownCategory.json()).toEqual({
        errors: [expect.objectContaining({ code: 'invalid_field', field: 'categoryId' })],
      });
      const invalid = await owner.post('v1/businesses', {
        data: { ...request, name: 'A', phone: 'llamar', hours: { FUNDAY: '9 a 18' } },
      });
      expect(invalid.status()).toBe(400);
      const fields = ((await invalid.json()) as { errors: { field: string | null }[] }).errors.map((e) => e.field);
      expect(fields).toEqual(expect.arrayContaining(['name', 'phone', expect.stringMatching(/^hours/)]));

      const registered = await owner.post('v1/businesses', { data: request });
      expect(registered.status()).toBe(201);
      expect(registered.headers()['location']).toMatch(/\/api\/v1\/businesses\/me$/);
      const business = await contentOf<Business>(registered);
      expect(business).toEqual({
        ...request,
        id: expect.any(String),
        categoryName: category?.name,
        status: 'ACTIVE',
        visible: true,
        createdAt: expect.any(String),
        updatedAt: expect.any(String),
      });
      await errorOf(await owner.post('v1/businesses', { data: request }), 409, 'business_already_registered');
      expect(withMilliseconds(await contentOf<Business>(await owner.get('v1/businesses/me')))).toEqual(
        withMilliseconds(business),
      );

      const edited = await owner.put('v1/businesses/me', {
        data: { ...request, address: 'Calle 25 de Mayo 45', hours: { FRIDAY: '9 a 18' } },
      });
      expect(edited.status()).toBe(200);
      expect(await contentOf(edited)).toMatchObject({
        id: business.id,
        address: 'Calle 25 de Mayo 45',
        hours: { FRIDAY: '9 a 18' },
        visible: true,
      });

      // Without the plan the owner still sees the business, hidden from members, and can't edit it.
      await endGrant(adminRequest, member);
      await expect
        .poll(async () => (await contentOf<Business>(await owner.get('v1/businesses/me'))).visible, entitlementUpdate)
        .toBe(false);
      await errorOf(await owner.put('v1/businesses/me', { data: request }), 403, 'subscription_required');
    },
  );
});
