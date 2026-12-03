import {
  contentOf,
  errorOf,
  expectRedeemed,
  issueCredential,
  promotionBody,
  publish,
  redeem,
  tokenOf,
  untilCounterReady,
  visibility,
  type RedemptionLimit,
} from '../fixtures/counter';
import { expect, test, type APIResponse } from '../fixtures/test';

const ownPromotionPath = 'v1/businesses/me/promotion';

async function expectLimitReached(response: APIResponse, limit: RedemptionLimit): Promise<void> {
  expect(response.status()).toBe(422);
  expect(await response.json()).toEqual({
    errors: [expect.objectContaining({ code: 'redemption_limit_reached', detail: { limit } })],
  });
}

// Spec 21 (redemption limits): a throwaway business owner with a paired synthetic counter phone, redeeming their own
// credentials (a BUSINESS plan is entitled), on local and n2a; never in prod. Each credential is new, so only the
// promotion's limit decides.
test.describe('redemption limits API', () => {
  test(
    'once per day refuses the second redemption of the day, once per promotion and no limit behave as set',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, memberRequest }) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const title = `Una vez por día ${tokenOf(owner)}`;

      const invalid = await owner.request.post(ownPromotionPath, {
        data: { ...promotionBody(title), redemptionLimit: 'TWICE_A_DAY' },
      });
      expect(invalid.status()).toBe(400);
      expect(await invalid.json()).toEqual({
        errors: [expect.objectContaining({ code: 'invalid_field', field: 'redemptionLimit' })],
      });
      const promotionId = await publish(owner, title, 'ONCE_PER_DAY');
      expect(await contentOf(await owner.request.get(ownPromotionPath))).toMatchObject({
        id: promotionId,
        redemptionLimit: 'ONCE_PER_DAY',
      });
      const device = await dataFactory.counterDevice(owner);
      await untilCounterReady(device, title);
      // Members see the rule on the promotion's detail.
      await expect
        .poll(async () => (await memberRequest.get(`v1/promotions/${promotionId}`)).status(), visibility)
        .toBe(200);
      expect(await contentOf(await memberRequest.get(`v1/promotions/${promotionId}`))).toMatchObject({
        redemptionLimit: 'ONCE_PER_DAY',
      });

      const redeemed = { memberDisplayName: owner.displayName, promotionTitle: title, method: 'QR' as const };
      await expectRedeemed(
        await redeem(device.request, { token: (await issueCredential(owner.request)).token }),
        redeemed,
      );
      const second = await issueCredential(owner.request);
      await expectLimitReached(await redeem(device.request, { token: second.token }), 'ONCE_PER_DAY');
      // The refused credential stays used.
      await errorOf(await redeem(device.request, { token: second.token }), 422, 'credential_used');
      const byWords = await issueCredential(owner.request);
      await expectLimitReached(await redeem(device.request, { words: byWords.words }), 'ONCE_PER_DAY');

      // An admin changes the limit: it applies to the redemptions from now on.
      const changed = await adminRequest.put(`v1/admin/promotions/${promotionId}`, {
        data: promotionBody(title, 'ONCE_PER_PROMOTION'),
      });
      expect(changed.status()).toBe(200);
      expect(await contentOf(changed)).toMatchObject({ redemptionLimit: 'ONCE_PER_PROMOTION' });
      await expectRedeemed(
        await redeem(device.request, { token: (await issueCredential(owner.request)).token }),
        redeemed,
      );
      const again = await issueCredential(owner.request);
      await expectLimitReached(await redeem(device.request, { token: again.token }), 'ONCE_PER_PROMOTION');

      // No limit (the default): every credential redeems.
      const unlimited = await owner.request.put(ownPromotionPath, { data: promotionBody(title, 'NONE') });
      expect(unlimited.status()).toBe(200);
      expect(await contentOf(unlimited)).toMatchObject({ redemptionLimit: 'NONE' });
      for (let round = 0; round < 2; round++) {
        await expectRedeemed(
          await redeem(device.request, { token: (await issueCredential(owner.request)).token }),
          redeemed,
        );
      }
    },
  );
});
