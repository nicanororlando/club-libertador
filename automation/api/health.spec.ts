import { expect, test } from '../fixtures/test';

test.describe('GET /api/health', () => {
  test('reports UP with the deployed version', { tag: ['@smoke', '@readonly', '@backend'] }, async ({ request }) => {
    const response = await request.get('health');

    expect(response.status()).toBe(200);
    expect(response.headers()['cache-control']).toContain('no-store');
    // The delivery health contract: a bare object, not the response envelope.
    const body: unknown = await response.json();
    expect(body).toEqual({ status: 'UP', version: expect.any(String) });

    const expectedVersion = process.env.EXPECTED_VERSION?.trim();
    if (expectedVersion) {
      expect(body).toMatchObject({ version: expectedVersion });
    }
  });
});
