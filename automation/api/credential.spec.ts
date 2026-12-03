import { expect, test, type APIRequestContext, type APIResponse } from '../fixtures/test';

type Credential = {
  qrUrl: string;
  words: string[];
  expiresAt: string;
  refreshAfterSeconds: number;
  memberDisplayName: string;
  plan: 'CUSTOMER' | 'BUSINESS' | 'PREMIUM' | null;
};

const credentialPath = 'v1/users/me/credential';
const perMinute = 12;
const lifetimeSeconds = 45;
// v1.{jti: 16 bytes base64url}.{expiry: Unix seconds}.{signature: 16 bytes base64url}: 59 characters.
const qrToken = /^v1\.([A-Za-z0-9_-]{22})\.(\d{10})\.([A-Za-z0-9_-]{22})$/;
// One lowercase Spanish word: letters, accents and ñ only (the curated lists of spec 17).
const spanishWord = /^[a-záéíóúüñ]+$/u;

async function contentOf<T>(response: APIResponse): Promise<T> {
  return ((await response.json()) as { content: T }).content;
}

async function errorOf(response: APIResponse, status: number, code: string): Promise<void> {
  expect(response.status()).toBe(status);
  expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code })] });
}

function issue(member: APIRequestContext): Promise<APIResponse> {
  return member.post(credentialPath);
}

/** The words as the counter compares them: without accents. */
function wordKey(words: string[]): string {
  return words.join(' ').normalize('NFD').replace(/\p{M}/gu, '');
}

async function expectCredential(response: APIResponse, web: string): Promise<Credential> {
  expect(response.status()).toBe(201);
  // A credential has no resource to read back.
  expect(response.headers()['location']).toBeUndefined();
  const credential = await contentOf<Credential>(response);
  expect(credential).toEqual({
    qrUrl: expect.any(String),
    words: [expect.stringMatching(spanishWord), expect.stringMatching(spanishWord)],
    expiresAt: expect.any(String),
    refreshAfterSeconds: 25,
    memberDisplayName: expect.any(String),
    plan: expect.stringMatching(/^(CUSTOMER|BUSINESS|PREMIUM)$/),
  });

  const qr = new URL(credential.qrUrl);
  expect(qr.origin).toBe(new URL(web).origin);
  const [, token = ''] = /^\/r\/(.+)$/.exec(qr.pathname) ?? [];
  const parts = qrToken.exec(token);
  expect(parts, `QR token ${token.length} characters`).not.toBeNull();
  const expiresAt = Date.parse(credential.expiresAt);
  expect(Number(parts?.[2]) * 1000).toBe(expiresAt);
  // Issued now (the server's clock, from the Date header, whole seconds), valid 45 s.
  const issuedAt = Date.parse(response.headers()['date'] ?? '');
  expect((expiresAt - issuedAt) / 1000).toBeGreaterThanOrEqual(lifetimeSeconds - 1);
  expect((expiresAt - issuedAt) / 1000).toBeLessThanOrEqual(lifetimeSeconds + 1);
  return credential;
}

// Spec 17 (live credential): POST /users/me/credential. The automation member (entitled) gets a couple of credentials;
// the rate limit runs on a throwaway member (12 per minute per member). Never in prod (it writes credentials).
test.describe('live credential API', () => {
  test('answers 401 without a token', { tag: ['@regression', '@backend'] }, async ({ request }) => {
    await errorOf(await issue(request), 401, 'unauthorized');
  });

  test(
    'issues a signed QR link and two Spanish words for an entitled member',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ memberRequest, env }) => {
      const me = await contentOf<{ displayName: string; plan: string | null }>(await memberRequest.get('v1/users/me'));

      const first = await expectCredential(await issue(memberRequest), env.web);
      expect(first).toMatchObject({ memberDisplayName: me.displayName, plan: me.plan });

      const second = await expectCredential(await issue(memberRequest), env.web);
      expect(second.qrUrl).not.toBe(first.qrUrl);
      // Two unexpired credentials never share their words.
      expect(wordKey(second.words)).not.toBe(wordKey(first.words));
    },
  );

  test(
    'refuses a member without a plan and limits a member to 12 credentials a minute',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, env }) => {
      const member = await dataFactory.member();
      await errorOf(await issue(member.request), 403, 'subscription_required');
      await dataFactory.complimentary(adminRequest, member, 'CUSTOMER');

      // The limit counts fixed minute windows; refused requests (403 above) don't count.
      const started = Date.now();
      const issued: number[] = [];
      let limited: APIResponse | undefined;
      for (let attempt = 0; attempt < 2 * perMinute + 1 && !limited; attempt++) {
        const response = await issue(member.request);
        if (response.status() === 429) {
          limited = response;
        } else {
          await expectCredential(response, env.web);
          issued.push(Date.now());
        }
      }

      expect(limited, 'a 429 within two windows').toBeDefined();
      if (!limited) {
        return;
      }
      await errorOf(limited, 429, 'rate_limited');
      const retryAfter = Number(limited.headers()['retry-after']);
      expect(retryAfter).toBeGreaterThanOrEqual(1);
      expect(retryAfter).toBeLessThanOrEqual(60);
      // When the whole burst fits in the window the 429 belongs to, exactly 12 went through; across a boundary, more.
      const elapsedSeconds = (Date.now() - started) / 1000;
      if (elapsedSeconds < 60 - retryAfter) {
        expect(issued).toHaveLength(perMinute);
      } else {
        expect(issued.length).toBeGreaterThanOrEqual(perMinute);
        expect(issued.length).toBeLessThanOrEqual(2 * perMinute);
      }
      if (retryAfter > 2) {
        await errorOf(await issue(member.request), 429, 'rate_limited');
      }
    },
  );
});
