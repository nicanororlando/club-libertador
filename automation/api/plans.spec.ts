import { expect, test } from '../fixtures/test';

type Plan = {
  code: string;
  displayName: string;
  priceArs: number;
  currency: string;
  freeMonths: number;
  features: string[];
  highlighted: boolean;
};

test.describe('GET /api/v1/plans', () => {
  test(
    'lists the three active plans in order, publicly cacheable',
    { tag: ['@smoke', '@readonly', '@backend'] },
    async ({ request }) => {
      const response = await request.get('v1/plans');

      expect(response.status()).toBe(200);
      const cacheControl = response.headers()['cache-control'] ?? '';
      expect(cacheControl).toContain('public');
      expect(cacheControl).toContain('max-age=300');
      const body = (await response.json()) as { content: Plan[] };
      expect(body).toMatchObject({
        content: expect.any(Array),
        metadata: expect.any(Object),
        links: expect.any(Array),
      });
      expect(body.content.map((plan) => plan.code)).toEqual(['CUSTOMER', 'BUSINESS', 'PREMIUM']);
      for (const plan of body.content) {
        expect(plan).toEqual({
          code: expect.any(String),
          displayName: expect.any(String),
          priceArs: expect.any(Number),
          currency: 'ARS',
          freeMonths: expect.any(Number),
          features: expect.arrayContaining([expect.any(String)]),
          highlighted: expect.any(Boolean),
        });
        expect(plan.priceArs).toBeGreaterThan(0);
      }
      expect(body.content.filter((plan) => plan.highlighted)).toHaveLength(1);
    },
  );
});
