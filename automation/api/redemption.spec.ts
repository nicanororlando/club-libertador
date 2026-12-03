import {
  contentOf,
  errorOf,
  expectRedeemed,
  issueCredential,
  publish,
  redeem,
  tokenOf,
  untilCounterReady,
  visibility,
} from '../fixtures/counter';
import { pairDevice } from '../fixtures/dataFactory';
import { expect, test, type APIRequestContext, type APIResponse } from '../fixtures/test';

type Device = { id: string; name: string; pairedAt: string; lastSeenAt: string };

const devicesPath = 'v1/businesses/me/devices';
const pairingCodesPath = `${devicesPath}/pairing-codes`;
const currentDevicePath = 'v1/devices/me';
// XXXX-XXXX from the Crockford base32 alphabet (no I, L, O, U).
const pairingCode = /^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$/;
const wrongWords = ['zzauto', 'qqninguna'];

async function devicesOf(owner: APIRequestContext): Promise<Device[]> {
  const response = await owner.get(devicesPath);
  expect(response.status(), `GET ${devicesPath}`).toBe(200);
  return contentOf<Device[]>(response);
}

/** The words as a hurried employee types them: no accents, upper case, extra spaces. */
function typed(words: readonly string[]): string[] {
  return words.map((word) => ` ${word.normalize('NFD').replace(/\p{M}/gu, '').toUpperCase()} `);
}

/** No error of the counter carries the member's data (DEC-001: an unpaired phone learns nothing). */
async function expectNoMemberData(response: APIResponse, displayName: string): Promise<void> {
  expect(await response.text()).not.toContain(displayName);
}

// Spec 18 (counter devices and redemption): throwaway business owners pair a synthetic counter phone through the API
// (an API context that keeps the `__Host-cl_device` cookie and sends the web's Origin), on local and n2a; never in prod.
// The owner shows their own credential (a BUSINESS plan is entitled), which saves a sign-up (5 per minute per IP).
test.describe('counter devices and redemption API', () => {
  test(
    'answers 401 to the owner routes without a token and 403 to a member without a business plan',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ request, memberRequest }) => {
      await errorOf(await request.get(devicesPath), 401, 'unauthorized');
      await errorOf(await memberRequest.get(devicesPath), 403, 'business_plan_required');
    },
  );

  test(
    'a phone that is not paired gets 401 device_not_paired and no member data',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ dataFactory, memberRequest }) => {
      const phone = await dataFactory.deviceClient();
      await errorOf(await phone.get(currentDevicePath), 401, 'device_not_paired');

      // A real, unused credential of the automation member, scanned by a phone that isn't paired.
      const credential = await issueCredential(memberRequest);
      const byToken = await redeem(phone, { token: credential.token });
      await errorOf(byToken, 401, 'device_not_paired');
      await expectNoMemberData(byToken, credential.memberDisplayName);
      const byWords = await redeem(phone, { words: credential.words });
      await errorOf(byWords, 401, 'device_not_paired');
      await expectNoMemberData(byWords, credential.memberDisplayName);
    },
  );

  test(
    'pairs a phone with a one-time code, redeems by QR and by words once each, and revokes it',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ adminRequest, dataFactory, playwright, env }, testInfo) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const title = `Café de regalo ${tokenOf(owner)}`;
      await publish(owner, title);

      const issued = await owner.request.post(pairingCodesPath);
      expect(issued.status()).toBe(201);
      const { code, expiresAt } = await contentOf<{ code: string; expiresAt: string }>(issued);
      expect(code).toMatch(pairingCode);
      const lifetimeMinutes = (Date.parse(expiresAt) - Date.parse(issued.headers()['date'] ?? '')) / 60_000;
      expect(lifetimeMinutes).toBeGreaterThan(9.9);
      expect(lifetimeMinutes).toBeLessThanOrEqual(10.1);

      const phone = await dataFactory.deviceClient();
      const invalid = await pairDevice(phone, code, '', testInfo);
      expect(invalid.status()).toBe(400);
      await errorOf(await pairDevice(phone, 'ZZZZ-ZZZZ', 'Caja auto', testInfo), 404, 'invalid_pairing_code');
      const paired = await pairDevice(phone, code, 'Caja auto', testInfo);
      expect(paired.status()).toBe(201);
      expect(await contentOf(paired)).toEqual({ deviceId: expect.any(String), businessName: owner.business.name });
      const { deviceId } = await contentOf<{ deviceId: string }>(paired);
      const cookie = paired
        .headersArray()
        .find((header) => header.name.toLowerCase() === 'set-cookie' && header.value.startsWith('__Host-cl_device='));
      const attributes = (cookie?.value ?? '').toLowerCase().split(/;\s*/);
      expect(attributes).toEqual(
        expect.arrayContaining(['path=/', 'secure', 'httponly', 'samesite=strict', 'max-age=31536000']),
      );
      expect(attributes.some((attribute) => attribute.startsWith('domain='))).toBe(false);
      // Single use.
      const other = await dataFactory.deviceClient();
      await errorOf(await pairDevice(other, code, 'Caja robada', testInfo), 404, 'invalid_pairing_code');

      const devices = await devicesOf(owner.request);
      expect(devices).toEqual([
        { id: deviceId, name: 'Caja auto', pairedAt: expect.any(String), lastSeenAt: expect.any(String) },
      ]);
      const device = { id: deviceId, name: 'Caja auto', businessName: owner.business.name, request: phone };
      await untilCounterReady(device, title);
      expect(await contentOf(await phone.get(currentDevicePath))).toEqual({
        deviceName: 'Caja auto',
        businessName: owner.business.name,
        promotion: { title, expiresAt: expect.any(String) },
      });

      // CSRF: the device's cookie without the web's Origin.
      const credential = await issueCredential(owner.request);
      const crossSite = await playwright.request.newContext({
        baseURL: `${env.api}/`,
        storageState: await phone.storageState(),
        extraHTTPHeaders: { Origin: 'https://evil.example' },
      });
      try {
        await errorOf(await redeem(crossSite, { token: credential.token }), 403, 'origin_not_allowed');
      } finally {
        await crossSite.dispose();
      }

      const expected = { memberDisplayName: owner.displayName, promotionTitle: title };
      await expectRedeemed(await redeem(phone, { token: credential.token }), { ...expected, method: 'QR' });
      await errorOf(await redeem(phone, { token: credential.token }), 422, 'credential_used');
      await errorOf(await redeem(phone, { token: `${credential.token.slice(0, -2)}AA` }), 422, 'credential_invalid');
      await errorOf(await redeem(phone, {}), 400, 'invalid_field');
      await errorOf(await redeem(phone, { token: credential.token, words: credential.words }), 400, 'invalid_field');

      const spoken = await issueCredential(owner.request);
      await expectRedeemed(await redeem(phone, { words: typed(spoken.words) }), { ...expected, method: 'WORDS' });
      await errorOf(await redeem(phone, { words: spoken.words }), 422, 'credential_used');

      // Without a visible promotion the counter has nothing to redeem (the credential is used anyway).
      expect((await owner.request.delete('v1/businesses/me/promotion')).status()).toBe(204);
      const noPromotion = await issueCredential(owner.request);
      await errorOf(await redeem(phone, { token: noPromotion.token }), 422, 'no_active_promotion');
      await errorOf(await redeem(phone, { token: noPromotion.token }), 422, 'credential_used');

      // The owner revokes the phone: its cookie stops working and is cleared.
      expect((await owner.request.delete(`${devicesPath}/${deviceId}`)).status()).toBe(204);
      await errorOf(await owner.request.delete(`${devicesPath}/${deviceId}`), 404, 'device_not_found');
      expect(await devicesOf(owner.request)).toEqual([]);
      const revoked = await phone.get(currentDevicePath);
      await errorOf(revoked, 401, 'device_not_paired');
      expect(revoked.headers()['set-cookie'] ?? '').toMatch(/^__Host-cl_device=;/);
    },
  );

  test(
    'refuses an inactive membership, a business whose owner lost the plan and a suspended business',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory }) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const title = `Postre de regalo ${tokenOf(owner)}`;
      await publish(owner, title);
      const device = await dataFactory.counterDevice(owner);
      await untilCounterReady(device, title);

      // The membership is read per request: a credential issued while entitled fails once the access ends.
      const member = await dataFactory.member();
      await dataFactory.complimentary(adminRequest, member, 'CUSTOMER');
      const credential = await issueCredential(member.request);
      expect((await adminRequest.delete(`v1/admin/members/${member.id}/complimentary`)).status()).toBe(204);
      const inactive = await redeem(device.request, { token: credential.token });
      await errorOf(inactive, 422, 'membership_inactive');
      await expectNoMemberData(inactive, member.displayName);

      // The owner's plan ends: the business is hidden, so its phones can't redeem (but stay paired).
      const ownerCredential = await issueCredential(owner.request);
      expect((await adminRequest.delete(`v1/admin/members/${owner.id}/complimentary`)).status()).toBe(204);
      await expect
        .poll(async () => (await redeem(device.request, { token: ownerCredential.token })).status(), visibility)
        .toBe(403);
      await errorOf(await redeem(device.request, { token: ownerCredential.token }), 403, 'business_not_visible');
      await errorOf(await device.request.get(currentDevicePath), 403, 'business_not_visible');

      // Back on a plan, then suspended by the club: the suspension revokes every phone of the business.
      await dataFactory.complimentary(adminRequest, owner, 'BUSINESS');
      await untilCounterReady(device, title);
      const suspended = await adminRequest.post(`v1/admin/businesses/${owner.business.id}/suspend`, {
        data: { reason: 'Auto: revisión de canjes' },
      });
      expect(suspended.status()).toBe(200);
      const right = await redeem(device.request, { token: ownerCredential.token });
      expect([401, 403], 'hidden at once (403), revoked a moment later (401)').toContain(right.status());
      await expectNoMemberData(right, owner.displayName);
      await expect.poll(async () => (await device.request.get(currentDevicePath)).status(), visibility).toBe(401);
      await errorOf(await redeem(device.request, { token: ownerCredential.token }), 401, 'device_not_paired');
      expect(await devicesOf(owner.request)).toEqual([]);
    },
  );

  test(
    'counts the listed phones in the envelope',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory }) => {
      const owner = await dataFactory.businessOwner(adminRequest);
      await dataFactory.counterDevice(owner);
      await dataFactory.counterDevice(owner);

      const response = await owner.request.get(devicesPath);

      expect(response.status()).toBe(200);
      const body = (await response.json()) as { content: Device[]; metadata: { contentItemCount: number } };
      expect(body.content).toHaveLength(2);
      expect(body.metadata.contentItemCount).toBe(2);
    },
  );

  test(
    'locks the words on a phone after five wrong attempts, while the QR keeps working',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory }) => {
      const owner = await dataFactory.businessOwner(adminRequest);
      const title = `2x1 en helados ${tokenOf(owner)}`;
      await publish(owner, title);
      const device = await dataFactory.counterDevice(owner);
      await untilCounterReady(device, title);

      for (let attempt = 1; attempt <= 5; attempt++) {
        await errorOf(await redeem(device.request, { words: wrongWords }), 422, 'credential_invalid');
      }
      const credential = await issueCredential(owner.request);
      const locked = await redeem(device.request, { words: credential.words });
      await errorOf(locked, 429, 'device_locked');
      const retryAfter = Number(locked.headers()['retry-after']);
      expect(retryAfter).toBeGreaterThanOrEqual(1);
      expect(retryAfter).toBeLessThanOrEqual(600);
      await expectNoMemberData(locked, owner.displayName);

      // The lock covers the words only; the same, still unused credential goes through by QR.
      await expectRedeemed(await redeem(device.request, { token: credential.token }), {
        memberDisplayName: owner.displayName,
        promotionTitle: title,
        method: 'QR',
      });
    },
  );
});
