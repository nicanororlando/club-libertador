import { issueCredential, publish, retryPairingAfterRateLimit, tokenOf, visibility } from '../fixtures/counter';
import type { StorageState } from '../fixtures/auth';
import { axeBuilder, expect, test, trackConsoleErrors, type Page } from '../fixtures/test';

// XXXX-XXXX from the Crockford base32 alphabet (no I, L, O, U).
const pairingCode = /^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$/;
// A shop phone starts with no session and no device cookie.
const freshPhone: StorageState = { cookies: [], origins: [] };
const qrName = /^Código QR de tu credencial\. Palabras: /;

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

/** The two words the member's `/credencial` shows (the QR's accessible name ends with them). */
async function wordsOnCredentialPage(page: Page): Promise<[string, string]> {
  await page.goto('/credencial');
  const qr = page.getByRole('img', { name: qrName });
  await expect(qr).toBeVisible();
  const [first = '', second = ''] = ((await qr.getAttribute('aria-label')) ?? '').replace(qrName, '').split(' ');
  return [first, second];
}

// Spec 18 (counter devices and redemption), web task: the owner shows a pairing code on `/comercio/dispositivos`, a
// second browser context (the shop's phone, no session) pairs on `/mostrador/vincular`, opens the member's QR link
// (`/r/:token`, what the native camera does) and falls back to the two words on `/mostrador`. The member is the owner
// (a BUSINESS plan is entitled), which saves a sign-up. Local and n2a; never in prod (pairing and redeeming write).
test.describe('counter phone', () => {
  test(
    'pairs the shop phone with a code, redeems a scanned QR and the two words in green, and unpairs it',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ adminRequest, dataFactory, pageAs, signedInPage, env }, testInfo) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const title = `Café de regalo ${tokenOf(owner)}`;
      const phoneName = `Caja ${tokenOf(owner).slice(0, 4)}`;
      await publish(owner, title);

      const ownerPage = await pageAs(owner);
      const ownerErrors = trackConsoleErrors(ownerPage, env);
      await ownerPage.goto('/comercio/dispositivos');
      await expect(ownerPage.getByRole('heading', { level: 1, name: 'Celulares del mostrador' })).toBeVisible();
      await expect(ownerPage.getByText('Todavía no vinculaste ningún celular.')).toBeVisible();
      await ownerPage.getByRole('button', { name: 'Vincular un celular' }).click();
      const panel = ownerPage
        .getByRole('article')
        .filter({ has: ownerPage.getByRole('heading', { name: 'Código para vincular' }) });
      const shownCode = panel.getByText(pairingCode);
      await expect(shownCode).toBeVisible();
      await expect(panel.getByText(/^Vence en (10:00|9:[0-5]\d)$/)).toBeVisible();
      await expect(panel).toContainText(`${env.web}/mostrador/vincular`);
      await expect(ownerPage.getByRole('button', { name: 'Generar otro código' })).toBeVisible();
      await expectNoViolations(ownerPage);
      const code = (await shownCode.textContent()) ?? '';

      const phone = await signedInPage(freshPhone);
      await retryPairingAfterRateLimit(phone.context(), env, testInfo);
      // Until the owner's access reaches the catalog the phone's business isn't visible (403); once unpaired, 401.
      const phoneErrors = trackConsoleErrors(phone, env, [
        { path: '/api/v1/devices/me', status: 403 },
        { path: '/api/v1/devices/me', status: 401 },
      ]);
      await phone.goto('/mostrador/vincular');
      await expect(phone.getByRole('heading', { level: 1, name: 'Vincular este celular' })).toBeVisible();
      await phone.getByRole('button', { name: 'Vincular', exact: true }).click();
      await expect(phone.getByText('Escribí el código de ocho caracteres.')).toBeVisible();
      await expect(phone.getByRole('textbox', { name: 'Código' })).toBeFocused();
      await expectNoViolations(phone);
      // Typed in lower case, as an employee would: the page sends it in upper case.
      await phone.getByRole('textbox', { name: 'Código' }).fill(code.toLowerCase());
      await phone.getByRole('textbox', { name: 'Nombre de este celular' }).fill(phoneName);
      const pairing = phone.waitForResponse(
        (response) => response.url().endsWith('/api/v1/devices') && response.request().method() === 'POST',
        // The shared `sensitive` limit may hold the pairing for several Retry-After waits, which extend the test's timeout.
        { timeout: 0 },
      );
      await phone.getByRole('button', { name: 'Vincular', exact: true }).click();

      expect((await pairing).status()).toBe(201);
      await expect(phone).toHaveURL(/\/mostrador$/);
      await expect(phone.getByText(`Este celular quedó vinculado a ${owner.business.name}.`)).toBeVisible();
      await expect(async () => {
        await phone.reload();
        await expect(phone.getByText(title, { exact: true })).toBeVisible({ timeout: 5_000 });
      }).toPass(visibility);
      await expect(phone.getByRole('heading', { level: 1, name: owner.business.name })).toBeVisible();
      await expect(phone.getByText(`Este celular: ${phoneName}`)).toBeVisible();
      await expect(phone.getByRole('heading', { name: 'Escaneá el QR del socio con la cámara' })).toBeVisible();
      await expectNoViolations(phone);
      // The owner's list picks the new phone up while the code is valid.
      await expect(ownerPage.getByText(phoneName, { exact: true })).toBeVisible({ timeout: 15_000 });

      // The member's QR opened by the phone's camera: a full-screen green answer with the name and the promotion.
      const scanned = await issueCredential(owner.request);
      await phone.goto(scanned.qrUrl);
      const success = phone.getByRole('region', { name: 'Canje registrado' });
      await expect(success).toBeVisible();
      await expect(success.getByText(owner.displayName, { exact: true })).toBeVisible();
      await expect(success.getByText(title, { exact: true })).toBeVisible();
      await expect(success.getByText(/^Registrado a las /)).toBeVisible();
      await expect(success.getByRole('heading', { level: 1, name: 'Canje registrado' })).toBeFocused();
      // The token leaves the address bar, so a reload opens the counter instead of redeeming again.
      await expect(phone).toHaveURL(/\/mostrador$/);
      await expectNoViolations(phone);
      await success.getByRole('link', { name: 'Listo' }).click();
      await expect(phone.getByRole('heading', { name: '¿No funciona la cámara?' })).toBeVisible();

      // The camera fails: the employee types the two words of the member's screen.
      const memberScreen = await pageAs(owner);
      const words = await wordsOnCredentialPage(memberScreen);
      await memberScreen.close();
      await phone.getByRole('button', { name: 'Verificar' }).click();
      await expect(phone.getByText('Escribí las dos palabras.')).toBeVisible();
      await phone.getByRole('textbox', { name: 'Primera palabra' }).fill(words[0].toUpperCase());
      await phone.getByRole('textbox', { name: 'Segunda palabra' }).fill(` ${words[1]} `);
      await phone.getByRole('button', { name: 'Verificar' }).click();
      const byWords = phone.getByRole('region', { name: 'Canje registrado' });
      await expect(byWords.getByText(owner.displayName, { exact: true })).toBeVisible();
      await expect(byWords.getByText(title, { exact: true })).toBeVisible();
      await byWords.getByRole('button', { name: 'Listo' }).click();
      await expect(phone.getByRole('heading', { level: 1, name: owner.business.name })).toBeVisible();

      // The owner's numbers count both redemptions at once.
      await ownerPage.goto('/comercio');
      await expect(ownerPage.getByRole('heading', { name: 'Visitas y canjes' })).toBeVisible();
      await expect(ownerPage.getByText(`Tu promoción "${title}" lleva 2 canjes.`)).toBeVisible();

      // The owner unpairs the phone: it is sent back to pairing.
      await ownerPage.goto('/comercio/dispositivos');
      await ownerPage.getByRole('button', { name: `Desvincular ${phoneName}` }).click();
      const dialog = ownerPage.getByRole('dialog', { name: `¿Desvincular "${phoneName}"?` });
      await expect(dialog).toBeVisible();
      await expectNoViolations(ownerPage);
      await dialog.getByRole('button', { name: 'Desvincular', exact: true }).click();
      await expect(ownerPage.getByText(`Desvinculamos "${phoneName}".`)).toBeVisible();
      await expect(ownerPage.getByText('Todavía no vinculaste ningún celular.')).toBeVisible();
      await phone.goto('/mostrador');
      await expect(phone).toHaveURL(/\/mostrador\/vincular$/);
      expect([...ownerErrors, ...phoneErrors]).toEqual([]);
    },
  );

  test(
    'a phone that is not paired opens a member QR and sees a red screen without member data',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ memberRequest, signedInPage, env }) => {
      const credential = await issueCredential(memberRequest);
      const phone = await signedInPage(freshPhone);
      const consoleErrors = trackConsoleErrors(phone, env, [{ path: '/api/v1/redemptions', status: 401 }]);

      await phone.goto(credential.qrUrl);

      const failure = phone.getByRole('region', { name: 'Este celular no está vinculado a un comercio' });
      await expect(failure).toBeVisible();
      await expect(
        failure.getByText('Para registrar canjes, el dueño del comercio tiene que vincular este celular.'),
      ).toBeVisible();
      await expect(failure.getByRole('link', { name: 'Vincular este celular' })).toHaveAttribute(
        'href',
        '/mostrador/vincular',
      );
      await expect(phone.getByText(credential.memberDisplayName)).toHaveCount(0);
      await expect(phone.getByRole('region', { name: 'Canje registrado' })).toHaveCount(0);
      await expectNoViolations(phone);
      expect(consoleErrors).toEqual([]);
    },
  );
});
