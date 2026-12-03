import {
  contentOf,
  expectRedeemed,
  issueCredential,
  publish,
  redeem,
  tokenOf,
  untilCounterReady,
} from '../fixtures/counter';
import { axeBuilder, expect, test, trackConsoleErrors, type Page } from '../fixtures/test';

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

// Spec 21 (redemption limits), web task: the owner picks "Límite por socio" in the promotion form, and the shop phone
// answers a second redemption of the day with a red screen. The phone is paired through the API
// (`dataFactory.counterDevice`) and its cookie moves into a browser context, which saves a UI pairing (ui/redemption.spec.ts
// covers it). The member is the owner (a BUSINESS plan is entitled). Local and n2a; never in prod.
test.describe('redemption limits on the web', () => {
  test(
    'the owner sets once per day in the form, and the phone shows the second redemption of the day in red',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, pageAs, signedInPage, env }) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const title = `Un café por día ${tokenOf(owner)}`;
      const promotionId = await publish(owner, title);
      const page = await pageAs(owner);
      const ownerErrors = trackConsoleErrors(page, env);
      await page.goto('/comercio/promocion');

      await page.getByRole('button', { name: 'Editar promoción' }).click();
      const limit = page.getByRole('combobox', { name: 'Límite por socio' });
      await expect(limit).toHaveValue('NONE');
      await expect(limit.getByRole('option')).toHaveText(['Sin límite', 'Una vez por día', 'Una sola vez']);
      await expect(page.getByText('Cuántas veces puede usar la promoción cada socio.', { exact: false })).toBeVisible();
      await limit.selectOption({ label: 'Una vez por día' });
      await expectNoViolations(page);
      await page.getByRole('button', { name: 'Guardar cambios' }).click();

      await expect(page.getByText('Guardamos los cambios.')).toBeVisible();
      await expect(page.getByText('1 canje por día', { exact: true })).toBeVisible();
      const saved = await owner.request.get('v1/businesses/me/promotion');
      expect(await contentOf(saved)).toMatchObject({ title, redemptionLimit: 'ONCE_PER_DAY' });

      const device = await dataFactory.counterDevice(owner);
      await untilCounterReady(device, title);
      // Members see the limit on the promotion's detail (the owner's BUSINESS plan browses too).
      await page.goto(`/promociones/${promotionId}`);
      await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible();
      await expect(page.getByText('1 canje por día', { exact: true })).toBeVisible();
      const first = await issueCredential(owner.request);
      await expectRedeemed(await redeem(device.request, { token: first.token }), {
        memberDisplayName: owner.displayName,
        promotionTitle: title,
        method: 'QR',
      });

      const phone = await signedInPage(await device.request.storageState());
      const phoneErrors = trackConsoleErrors(phone, env, [{ path: '/api/v1/redemptions', status: 422 }]);
      const second = await issueCredential(owner.request);
      await phone.goto(second.qrUrl);

      const refused = phone.getByRole('region', { name: 'Ya usó esta promoción hoy' });
      await expect(refused).toBeVisible();
      await expect(
        refused.getByText('La promoción permite un canje por día. Puede volver a usarla mañana.'),
      ).toBeVisible();
      await expect(phone.getByText(owner.displayName)).toHaveCount(0);
      await expectNoViolations(phone);
      await refused.getByRole('link', { name: 'Volver' }).click();
      await expect(phone.getByRole('heading', { level: 1, name: owner.business.name })).toBeVisible();
      expect([...ownerErrors, ...phoneErrors]).toEqual([]);
    },
  );
});
