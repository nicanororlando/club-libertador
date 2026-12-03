import { authAllowlistFor } from '../config/environments';
import { blockApiWrites, blockBrowserWrites, isAllowlistedAuthWrite } from './guards';
import { expect, test } from './test';

// Proves the production-safety guards with the read-only mode forced on; runs locally only (project `guards`).
// Self-contained: the page is stubbed and nothing reaches a real server.
const stubOrigin = 'http://guards.invalid';

test.describe('read-only guards', () => {
  test.use({ forceReadonly: true });

  // The title must not contain the tag itself: Playwright reads tags from titles too.
  test.fail('fails a test that lacks the read-only tag before its body runs', { tag: '@guard' }, async () => {
    expect(true).toBe(true);
  });

  test('aborts a browser POST', { tag: ['@guard', '@readonly'] }, async ({ page }) => {
    await page.route(`${stubOrigin}/**`, (route) =>
      route.request().method() === 'GET'
        ? route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>stub</title>' })
        : route.fallback(),
    );
    await page.goto(`${stubOrigin}/`);

    const failed = page.waitForEvent('requestfailed', (request) => request.method() === 'POST');
    await page.evaluate(() => fetch('/write', { method: 'POST', body: '{}' }).catch(() => undefined));

    expect((await failed).failure()?.errorText).toContain('ERR_BLOCKED_BY_CLIENT');
  });

  test('blocks API writes', { tag: ['@guard', '@readonly'] }, async ({ request }) => {
    await expect(request.post(`${stubOrigin}/write`)).rejects.toThrow(/write blocked in read-only environment/);
    await expect(request.fetch(`${stubOrigin}/write`, { method: 'DELETE' })).rejects.toThrow(
      /write blocked in read-only environment/,
    );
  });

  test('blocks writes through page.request', { tag: ['@guard', '@readonly'] }, async ({ page }) => {
    await expect(page.request.post(`${stubOrigin}/write`)).rejects.toThrow(/write blocked in read-only environment/);
  });

  test('blocks writes through context.request', { tag: ['@guard', '@readonly'] }, async ({ context }) => {
    await expect(context.request.delete(`${stubOrigin}/write`)).rejects.toThrow(
      /write blocked in read-only environment/,
    );
  });

  test('blocks writes through a new request context', { tag: ['@guard', '@readonly'] }, async ({ playwright }) => {
    const request = await playwright.request.newContext();
    try {
      await expect(request.put(`${stubOrigin}/write`)).rejects.toThrow(/write blocked in read-only environment/);
    } finally {
      await request.dispose();
    }
  });

  test('blocks service workers', { tag: ['@guard', '@readonly'] }, async ({ serviceWorkers }) => {
    // A service worker's requests bypass context.route, so the browser guard would miss them.
    expect(serviceWorkers).toBe('block');
  });

  test('makes dataFactory throw', { tag: ['@guard', '@readonly'] }, async ({ dataFactory }) => {
    expect(() => dataFactory.id('member')).toThrow(/write blocked in read-only environment/);
  });
});

// READONLY_AUTH_ALLOWLIST: the identity provider's login and token endpoints are the only writes a read-only run sends.
test.describe('read-only auth allowlist', () => {
  const allowlist = authAllowlistFor('guards.invalid').map((url) => url.replace('https://', 'http://'));

  test('matches only the tenant login, token and authorize endpoints', { tag: ['@guard', '@readonly'] }, () => {
    expect(authAllowlistFor('auth.example.invalid')).toEqual([
      'https://auth.example.invalid/u/login',
      'https://auth.example.invalid/oauth/token',
      'https://auth.example.invalid/authorize',
    ]);
    expect(authAllowlistFor(undefined)).toEqual([]);
    expect(isAllowlistedAuthWrite(`${stubOrigin}/u/login/password?state=abc`, allowlist)).toBe(true);
    expect(isAllowlistedAuthWrite(`${stubOrigin}/oauth/token`, allowlist)).toBe(true);
    expect(isAllowlistedAuthWrite(`${stubOrigin}/u/loginx`, allowlist)).toBe(false);
    expect(isAllowlistedAuthWrite(`${stubOrigin}/api/v1/users/me`, allowlist)).toBe(false);
    expect(isAllowlistedAuthWrite('http://other.invalid/oauth/token', allowlist)).toBe(false);
    expect(isAllowlistedAuthWrite('/oauth/token', allowlist)).toBe(false);
  });

  test('lets the API guard send only allowlisted writes', { tag: ['@guard', '@readonly'] }, async ({ request }) => {
    const guarded = blockApiWrites(request, allowlist);

    // The allowlisted write gets past the guard and fails on the network (.invalid never resolves).
    const allowed = await guarded.post(`${stubOrigin}/oauth/token`).catch((error: unknown) => error);
    expect(String(allowed)).not.toMatch(/write blocked/);
    await expect(guarded.post(`${stubOrigin}/write`)).rejects.toThrow(/write blocked in read-only environment/);
    await expect(guarded.post('http://other.invalid/oauth/token')).rejects.toThrow(
      /write blocked in read-only environment/,
    );
  });

  test('lets the browser guard send only allowlisted writes', { tag: ['@guard', '@readonly'] }, async ({ browser }) => {
    const context = await browser.newContext({ serviceWorkers: 'block' });
    try {
      await blockBrowserWrites(context, allowlist);
      const page = await context.newPage();
      await page.route(`${stubOrigin}/**`, (route) =>
        route.request().method() === 'GET'
          ? route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>stub</title>' })
          : route.fallback(),
      );
      await page.goto(`${stubOrigin}/`);
      const failures = new Map<string, string | undefined>();
      page.on('requestfailed', (request) =>
        failures.set(new URL(request.url()).pathname, request.failure()?.errorText),
      );

      await page.evaluate(async () => {
        await Promise.allSettled([fetch('/oauth/token', { method: 'POST' }), fetch('/write', { method: 'POST' })]);
      });

      expect(failures.get('/write')).toContain('ERR_BLOCKED_BY_CLIENT');
      expect(failures.get('/oauth/token')).not.toContain('ERR_BLOCKED_BY_CLIENT');
    } finally {
      await context.close();
    }
  });
});
