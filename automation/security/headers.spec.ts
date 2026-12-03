import type { Environment } from '../config/environments';
import { expect, test } from '../fixtures/test';

type Headers = Record<string, string>;

const oneYearInSeconds = 31_536_000;

// Baseline of .github/playbooks/security.md › Security headers baseline.
function expectEnvironmentHeaders(headers: Headers, env: Environment): void {
  if (env.name !== 'local') {
    const hsts = headers['strict-transport-security'] ?? '';
    expect(Number(/max-age=(\d+)/.exec(hsts)?.[1] ?? 0)).toBeGreaterThanOrEqual(oneYearInSeconds);
    expect(hsts).toContain('includeSubDomains');
  }
  if (env.name === 'n2a') {
    expect(headers['x-robots-tag']).toMatch(/noindex/);
  } else {
    expect(headers['x-robots-tag'] ?? '').not.toMatch(/noindex/);
  }
}

function expectNoServerVersion(headers: Headers): void {
  expect(headers['server'] ?? '').not.toMatch(/\d/);
  expect(headers['x-powered-by'] ?? '').not.toMatch(/\d/);
}

test.describe('security headers', () => {
  test(
    'web pages carry the header baseline',
    { tag: ['@smoke', '@security', '@readonly'] },
    async ({ request, env }) => {
      test.skip(
        env.name === 'local',
        'The web headers come from the edge (public/_headers); the Vite dev server does not serve them',
      );
      const response = await request.get('/');
      const headers = response.headers();

      expect(response.status()).toBe(200);
      expectEnvironmentHeaders(headers, env);
      expectNoServerVersion(headers);
      for (const directive of [
        "default-src 'self'",
        "frame-ancestors 'none'",
        "object-src 'none'",
        "base-uri 'self'",
      ]) {
        expect(headers['content-security-policy']).toContain(directive);
      }
      expect(headers['x-content-type-options']).toBe('nosniff');
      expect(headers['referrer-policy']).toBe('strict-origin-when-cross-origin');
      expect(headers['permissions-policy']).toMatch(/\w+=\(\)/);
      expect(headers['cross-origin-opener-policy']).toBe('same-origin');
      expect(headers['x-frame-options']).toBe('DENY');
    },
  );

  test(
    'the API carries the header baseline',
    { tag: ['@smoke', '@security', '@readonly', '@backend'] },
    async ({ request, env }) => {
      const response = await request.get(`${env.api}/health`);
      const headers = response.headers();

      expect(response.status()).toBe(200);
      expectEnvironmentHeaders(headers, env);
      expectNoServerVersion(headers);
      expect(headers['x-content-type-options']).toBe('nosniff');
      expect(headers['cache-control']).toContain('no-store');
    },
  );
});
