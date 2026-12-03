import { expect, test } from '../fixtures/test';

test.describe('unauthenticated access', () => {
  // Until sign-in exists (spec 07), any non-health route proves the API's authenticated fallback policy.
  test(
    'a protected route without a token answers 401 with the error envelope',
    { tag: ['@smoke', '@security', '@readonly', '@backend'] },
    async ({ request, env }) => {
      const response = await request.get(`${env.api}/v1/users/me`);

      expect(response.status()).toBe(401);
      expect(await response.json()).toEqual({
        errors: [expect.objectContaining({ code: 'unauthorized', description: expect.any(String) })],
      });
    },
  );
});
