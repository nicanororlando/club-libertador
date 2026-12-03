import { expect, test, type APIRequest, type APIResponse } from '../fixtures/test';

const originUrl = process.env.ORIGIN_DIRECT_URL?.trim();

/** GET on the Container App's own URL, without the edge access headers (they belong to the edge, not the origin). */
async function getFromOrigin(factory: APIRequest, path: string): Promise<{ status: number; body: unknown }> {
  const request = await factory.newContext({ baseURL: originUrl });
  try {
    const response: APIResponse = await request.get(path);
    return { status: response.status(), body: await response.json().catch(() => undefined) };
  } finally {
    await request.dispose();
  }
}

// Spec 03 (infra foundation): the Container App only answers requests that came through the edge Worker, which adds
// X-Origin-Secret. ORIGIN_DIRECT_URL is the Terraform output `origin_direct_url` (https://{container app FQDN}); the
// local stack has no edge, so it runs on n2a and, after go-live, prod.
test.describe('direct origin', () => {
  test.beforeEach(({ env }) => {
    test.skip(env.name === 'local', 'The local stack has no edge and no origin secret');
    test.skip(!originUrl, `ORIGIN_DIRECT_URL not set for ${env.name}`);
  });

  test(
    'refuses a request that skipped the edge',
    { tag: ['@smoke', '@security', '@readonly', '@backend'] },
    async ({ playwright }) => {
      const { status, body } = await getFromOrigin(playwright.request, '/api/health');

      expect(status).toBe(403);
      expect(body).toEqual({ errors: [expect.objectContaining({ code: 'origin_forbidden' })] });
    },
  );

  test(
    'keeps the platform probes reachable',
    { tag: ['@regression', '@security', '@readonly', '@backend'] },
    async ({ playwright }) => {
      const { status } = await getFromOrigin(playwright.request, '/api/health/live');

      expect(status).toBe(200);
    },
  );
});
