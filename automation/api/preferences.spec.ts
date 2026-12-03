import { createECDH, randomBytes } from 'node:crypto';
import { contentOf, errorOf } from '../fixtures/counter';
import { expect, test, type APIRequestContext, type APIResponse, type TestInfo } from '../fixtures/test';

type Preferences = {
  theme: 'SYSTEM' | 'LIGHT' | 'DARK';
  textSize: 'NORMAL' | 'LARGE';
  favoriteCategoryIds: string[];
  notifyNewPromotions: boolean;
};

type PushSubscription = { endpoint: string; keys: { p256dh: string; auth: string } };

const preferencesPath = 'v1/users/me/preferences';
const publicKeyPath = 'v1/push/public-key';
const subscriptionsPath = 'v1/users/me/push-subscriptions';
const defaults: Preferences = {
  theme: 'SYSTEM',
  textSize: 'NORMAL',
  favoriteCategoryIds: [],
  notifyNewPromotions: false,
};

/** What a browser's `PushSubscription.toJSON()` sends: a P-256 public key and a 16-byte secret (base64url). */
function subscription(endpoint: string): PushSubscription {
  const ecdh = createECDH('prime256v1');
  ecdh.generateKeys();
  return {
    endpoint,
    keys: { p256dh: ecdh.getPublicKey().toString('base64url'), auth: randomBytes(16).toString('base64url') },
  };
}

/** A unique endpoint path, as push services issue them (nothing is ever sent to it: no promotion targets these members). */
function endpointAt(origin: string): string {
  return `${origin}/auto-${randomBytes(12).toString('hex')}`;
}

async function expectInvalid(response: APIResponse, field: string): Promise<void> {
  expect(response.status()).toBe(400);
  expect(await response.json()).toEqual({
    errors: expect.arrayContaining([expect.objectContaining({ code: 'invalid_field', field })]),
  });
}

/** Push stays off (503 push_unavailable) until the environment has its VAPID keys (n2a and prod: the owner sets them). */
async function skipWithoutPush(request: APIRequestContext, testInfo: TestInfo): Promise<string> {
  const response = await request.get(publicKeyPath);
  testInfo.skip(response.status() === 503, 'Push is not configured here yet (VAPID keys pending owner)');
  expect(response.status(), `GET ${publicKeyPath}`).toBe(200);
  return (await contentOf<{ publicKey: string }>(response)).publicKey;
}

function subscribe(member: APIRequestContext, body: unknown): Promise<APIResponse> {
  return member.post(subscriptionsPath, { data: body });
}

function unsubscribe(member: APIRequestContext, endpoint: string): Promise<APIResponse> {
  return member.delete(subscriptionsPath, { data: { endpoint } });
}

async function expectSubscribed(response: APIResponse, pushService: string): Promise<string> {
  expect(response.status(), `POST ${subscriptionsPath}`).toBe(201);
  const content = await contentOf<{ id: string; pushService: string; createdAt: string }>(response);
  // Only the push service's host comes back, never the endpoint or the keys.
  expect(content).toEqual({ id: expect.any(String), pushService, createdAt: expect.any(String) });
  return content.id;
}

// Spec 20 (preferences and push), automation task: the preferences and push subscription routes. Writes happen only on
// throwaway members (dataFactory.member()), so the automation member keeps the defaults its pages are tested with.
// Delivering a notification needs a real browser push service, so it is covered by club-api's integration tests with a
// stub push client; here the subscriptions point at unique, never-notified endpoints of the allowed push services.
test.describe('preferences API', () => {
  test(
    'reads the member preferences',
    { tag: ['@smoke', '@regression', '@readonly', '@backend'] },
    async ({ memberRequest }) => {
      const response = await memberRequest.get(preferencesPath);

      expect(response.status()).toBe(200);
      expect(await contentOf(response)).toEqual({
        theme: expect.stringMatching(/^(SYSTEM|LIGHT|DARK)$/),
        textSize: expect.stringMatching(/^(NORMAL|LARGE)$/),
        favoriteCategoryIds: expect.any(Array),
        notifyNewPromotions: expect.any(Boolean),
      });
    },
  );

  test('answers 401 without a token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    await errorOf(await request.get(preferencesPath), 401, 'unauthorized');
  });

  test(
    'starts with the defaults, saves the preferences with favorites in order, and refuses invalid ones',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, request }) => {
      await errorOf(await request.put(preferencesPath, { data: defaults }), 401, 'unauthorized');
      const member = await dataFactory.member();
      expect(await contentOf(await member.request.get(preferencesPath))).toEqual(defaults);

      const categories = await contentOf<{ id: string }[]>(await member.request.get('v1/categories'));
      expect(categories.length).toBeGreaterThanOrEqual(2);
      // The member's order, not the categories' order.
      const favorites = [categories[1]!.id, categories[0]!.id];
      const chosen: Preferences = {
        theme: 'DARK',
        textSize: 'LARGE',
        favoriteCategoryIds: favorites,
        notifyNewPromotions: true,
      };
      const saved = await member.request.put(preferencesPath, { data: chosen });
      expect(saved.status()).toBe(200);
      expect(await contentOf(saved)).toEqual(chosen);
      expect(await contentOf(await member.request.get(preferencesPath))).toEqual(chosen);

      const eleven = Array.from({ length: 11 }, (_, index) => `auto-category-${index}`);
      await expectInvalid(
        await member.request.put(preferencesPath, { data: { ...chosen, favoriteCategoryIds: eleven } }),
        'favoriteCategoryIds',
      );
      await expectInvalid(
        await member.request.put(preferencesPath, {
          data: { ...chosen, favoriteCategoryIds: [favorites[0], favorites[0]] },
        }),
        'favoriteCategoryIds',
      );
      // PUT replaces everything: every field is required.
      await expectInvalid(await member.request.put(preferencesPath, { data: { theme: 'LIGHT' } }), 'textSize');
      const unknownTheme = await member.request.put(preferencesPath, { data: { ...chosen, theme: 'BLUE' } });
      expect(unknownTheme.status()).toBe(400);
      expect(await unknownTheme.json()).toEqual({ errors: [expect.objectContaining({ code: 'invalid_request' })] });
      // Nothing of the refused requests was kept.
      expect(await contentOf(await member.request.get(preferencesPath))).toEqual(chosen);

      // Ten favorites is the most, and the defaults can be restored.
      const ten = eleven.slice(0, 10);
      const most = await member.request.put(preferencesPath, { data: { ...chosen, favoriteCategoryIds: ten } });
      expect(await contentOf(most)).toMatchObject({ favoriteCategoryIds: ten });
      expect(await contentOf(await member.request.put(preferencesPath, { data: defaults }))).toEqual(defaults);
    },
  );
});

test.describe('push subscriptions API', () => {
  test(
    'publishes the VAPID public key to anyone',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ request }, testInfo) => {
      const publicKey = await skipWithoutPush(request, testInfo);

      // An uncompressed P-256 point, base64url without padding.
      expect(publicKey).toMatch(/^[A-Za-z0-9_-]{87}$/);
      const point = Buffer.from(publicKey, 'base64url');
      expect(point).toHaveLength(65);
      expect(point[0]).toBe(0x04);
    },
  );

  test(
    'registers only https endpoints of the known push services, at most 10 times an hour',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, request }, testInfo) => {
      await skipWithoutPush(request, testInfo);
      const fcm = subscription(endpointAt('https://fcm.googleapis.com/fcm/send'));
      await errorOf(await subscribe(request, fcm), 401, 'unauthorized');
      await errorOf(await unsubscribe(request, fcm.endpoint), 401, 'unauthorized');
      const member = await dataFactory.member();

      // SSRF: never a host or scheme outside the allowlist (each refusal counts toward the hourly limit).
      await expectInvalid(
        await subscribe(member.request, subscription(endpointAt('http://fcm.googleapis.com/fcm/send'))),
        'endpoint',
      );
      await expectInvalid(
        await subscribe(member.request, subscription(endpointAt('https://evil.example/push'))),
        'endpoint',
      );
      await expectInvalid(
        await subscribe(member.request, subscription(endpointAt('https://web.push.apple.com.evil.example/push'))),
        'endpoint',
      );
      await expectInvalid(
        await subscribe(member.request, subscription(endpointAt('https://fcm.googleapis.com:8443/fcm/send'))),
        'endpoint',
      );
      await expectInvalid(
        await subscribe(member.request, { ...fcm, keys: { ...fcm.keys, p256dh: 'BAAA' } }),
        'keys.p256dh',
      );
      await expectInvalid(
        await subscribe(member.request, { ...fcm, keys: { ...fcm.keys, auth: randomBytes(15).toString('base64url') } }),
        'keys.auth',
      );

      const allowed = [
        [fcm, 'fcm.googleapis.com'],
        [
          subscription(endpointAt('https://updates.push.services.mozilla.com/wpush/v2')),
          'updates.push.services.mozilla.com',
        ],
        [subscription(endpointAt('https://web.push.apple.com/QGt')), 'web.push.apple.com'],
        [subscription(endpointAt('https://wns2-par02p.notify.windows.com/w')), 'wns2-par02p.notify.windows.com'],
      ] as const;
      for (const [body, pushService] of allowed) {
        await expectSubscribed(await subscribe(member.request, body), pushService);
      }

      const limited = await subscribe(member.request, subscription(endpointAt('https://fcm.googleapis.com/fcm/send')));
      await errorOf(limited, 429, 'rate_limited');
      expect(Number(limited.headers()['retry-after'])).toBeGreaterThanOrEqual(1);

      // Unsubscribing isn't limited: each of the four goes once.
      for (const [body] of allowed) {
        expect((await unsubscribe(member.request, body.endpoint)).status()).toBe(204);
      }
      await errorOf(await unsubscribe(member.request, fcm.endpoint), 404, 'push_subscription_not_found');
    },
  );

  test(
    'reassigns an endpoint to the member who registers it last, and only that member deletes it',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, request }, testInfo) => {
      await skipWithoutPush(request, testInfo);
      const first = await dataFactory.member();
      const second = await dataFactory.member();
      const endpoint = endpointAt('https://fcm.googleapis.com/fcm/send');

      const id = await expectSubscribed(await subscribe(first.request, subscription(endpoint)), 'fcm.googleapis.com');
      // The same browser signed in as someone else: the endpoint (one row) moves to the new member with new keys.
      expect(
        await expectSubscribed(await subscribe(second.request, subscription(endpoint)), 'fcm.googleapis.com'),
      ).toBe(id);
      await errorOf(await unsubscribe(first.request, endpoint), 404, 'push_subscription_not_found');

      const noBody = await second.request.delete(subscriptionsPath);
      expect(noBody.status()).toBe(400);
      await expectInvalid(await unsubscribe(second.request, ''), 'endpoint');
      expect((await unsubscribe(second.request, endpoint)).status()).toBe(204);
      await errorOf(await unsubscribe(second.request, endpoint), 404, 'push_subscription_not_found');
    },
  );
});
