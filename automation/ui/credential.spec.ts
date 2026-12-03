import { axeBuilder, expect, test, trackConsoleErrors, type Page } from '../fixtures/test';

const qrName = /^Código QR de tu credencial\. Palabras: /;

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

// Spec 17 (live credential), web task 3: `/credencial`. Every credential is a POST that writes, so this runs on local
// and n2a only. The automation member is entitled; the page's clock is Playwright's, so the 25-second renewal is a
// fast-forward instead of a wait (the API allows 12 credentials a minute per member).
test.describe('live credential', () => {
  test(
    'shows the member a QR and two words, and renews them',
    { tag: ['@regression', '@backend'] },
    async ({ memberPage, env }) => {
      const consoleErrors = trackConsoleErrors(memberPage, env);
      await memberPage.clock.install();
      await memberPage.goto('/credencial');

      await expect(memberPage.getByRole('heading', { level: 1, name: 'Tu credencial' })).toBeVisible();
      const qr = memberPage.getByRole('img', { name: qrName });
      await expect(qr).toBeVisible();
      const label = (await qr.getAttribute('aria-label')) ?? '';
      const words = label.replace(qrName, '');
      expect(words).toMatch(/^[a-záéíóúüñ]+ [a-záéíóúüñ]+$/u);
      await expect(memberPage.getByText(words, { exact: true })).toBeVisible();
      await expect(memberPage.getByText('Palabras de hoy')).toBeVisible();
      await expect(memberPage.getByText(/^Se renueva en \d+ s$/)).toBeVisible();
      await expect(memberPage.getByRole('link', { name: 'Cerrar credencial' })).toHaveAttribute('href', '/');
      await expectNoViolations(memberPage);

      await memberPage.clock.fastForward(26_000);

      await expect.poll(() => qr.getAttribute('aria-label')).not.toBe(label);
      await expect(qr).toHaveAttribute('aria-label', qrName);
      await expect(memberPage.getByText(words, { exact: true })).toHaveCount(0);
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'tells a member without a plan that the membership is not active',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, pageAs }) => {
      const member = await dataFactory.member();
      const page = await pageAs(member);
      await page.goto('/credencial');

      const notice = page.getByRole('alert').filter({ hasText: 'Tu membresía no está activa' });
      await expect(notice.getByRole('heading', { name: 'Tu membresía no está activa' })).toBeVisible();
      await expect(notice.getByRole('link', { name: 'Ver mi membresía' })).toHaveAttribute('href', '/membresia');
      await expect(page.getByRole('img', { name: qrName })).toHaveCount(0);
      await expectNoViolations(page);
    },
  );
});
