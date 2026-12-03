import { readFile } from 'node:fs/promises';
import {
  businessDate,
  expectRedeemed,
  issueCredential,
  publish,
  redeem,
  tokenOf,
  untilCounterReady,
} from '../fixtures/counter';
import { axeBuilder, expect, test, trackConsoleErrors, type Page } from '../fixtures/test';

const dayMs = 24 * 60 * 60_000;
const csvHeader = 'Fecha;Comercio;Promoción;Socio;Método';

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

// Spec 19 (redemption insights), web task: `/admin/canjes` as the admin account (adminPage) over a throwaway business
// with two redemptions (QR and words) from a phone paired through the API; also the dashboard's "Canjes de hoy" card.
// Local and n2a; never in prod (redeeming writes, and prod automation never uses an admin account).
test.describe('admin redemption report', () => {
  test(
    'filters the redemptions by day and business, and downloads them as CSV',
    { tag: ['@regression', '@backend'] },
    async ({ adminPage, adminRequest, dataFactory, env }) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const { name: businessName } = owner.business;
      const title = `Reporte ${tokenOf(owner)}`;
      await publish(owner, title);
      const device = await dataFactory.counterDevice(owner);
      await untilCounterReady(device, title);
      const expected = { memberDisplayName: owner.displayName, promotionTitle: title };
      const byQr = await issueCredential(owner.request);
      await expectRedeemed(await redeem(device.request, { token: byQr.token }), { ...expected, method: 'QR' });
      const byWords = await issueCredential(owner.request);
      await expectRedeemed(await redeem(device.request, { words: byWords.words }), { ...expected, method: 'WORDS' });
      const consoleErrors = trackConsoleErrors(adminPage, env);

      await adminPage.goto('/admin');
      const stats = adminPage
        .getByRole('article')
        .filter({ has: adminPage.getByRole('heading', { name: 'Canjes de hoy' }) });
      await expect(stats.getByText('Últimos 7 días')).toBeVisible();
      await expect(stats.getByText('Últimos 30 días')).toBeVisible();

      await adminPage.goto('/admin/canjes');
      await expect(adminPage.getByRole('heading', { level: 1, name: 'Canjes' })).toBeVisible();
      const today = businessDate();
      // The last 7 club days by default.
      await expect(adminPage.getByLabel('Hasta', { exact: true })).toHaveValue(today);
      await expect(adminPage.getByLabel('Desde', { exact: true })).toHaveValue(businessDate(Date.now() - 6 * dayMs));
      await adminPage.getByRole('searchbox', { name: 'Buscar comercio' }).fill(businessName);
      await adminPage.getByRole('combobox', { name: 'Comercio' }).selectOption({ label: businessName });

      const table = adminPage.getByRole('table', { name: 'Canjes registrados' });
      const rows = table.getByRole('row').filter({ hasText: businessName });
      await expect(rows).toHaveCount(2);
      await expect(rows.filter({ hasText: 'Palabras' })).toContainText([`${title}${owner.displayName}`]);
      await expect(rows.filter({ hasText: 'QR' })).toHaveCount(1);
      await expect(adminPage.getByText('Mostrando 2 de 2')).toBeVisible();
      await expectNoViolations(adminPage);

      // "Desde" after "Hasta" asks nothing from the API and can't be downloaded.
      await adminPage.getByLabel('Desde', { exact: true }).fill(businessDate(Date.now() + dayMs));
      await expect(
        adminPage.getByText('Elegí "Desde" antes que "Hasta", con hasta 366 días entre las dos fechas.'),
      ).toBeVisible();
      await expect(adminPage.getByRole('button', { name: 'Descargar CSV' })).toBeDisabled();
      await expectNoViolations(adminPage);
      // Yesterday only: nothing for this business, created today.
      const yesterday = businessDate(Date.now() - dayMs);
      await adminPage.getByLabel('Desde', { exact: true }).fill(yesterday);
      await adminPage.getByLabel('Hasta', { exact: true }).fill(yesterday);
      await expect(table.getByText('No hay canjes con esos filtros.')).toBeVisible();
      await adminPage.getByLabel('Hasta', { exact: true }).fill(today);
      await adminPage.getByLabel('Desde', { exact: true }).fill(today);
      await expect(rows).toHaveCount(2);

      const [download] = await Promise.all([
        adminPage.waitForEvent('download'),
        adminPage.getByRole('button', { name: 'Descargar CSV' }).click(),
      ]);
      expect(download.suggestedFilename()).toBe(`canjes-${today}-${today}.csv`);
      await expect(adminPage.getByText('Descargamos el CSV.')).toBeVisible();
      const csv = await readFile(await download.path(), 'utf8');
      // UTF-8 with BOM, ';' and CRLF for Spanish Excel; only this business (the filter), newest first.
      expect(csv.startsWith(`\uFEFF${csvHeader}\r\n`)).toBe(true);
      const lines = csv
        .replace(/^\uFEFF/, '')
        .trimEnd()
        .split('\r\n');
      expect(lines).toHaveLength(3);
      const dateTime = String.raw`\d{2}/\d{2}/\d{4} \d{2}:\d{2}`;
      expect(lines[1]).toMatch(new RegExp(`^${dateTime};${businessName};${title};${owner.displayName};Palabras$`));
      expect(lines[2]).toMatch(new RegExp(`^${dateTime};${businessName};${title};${owner.displayName};QR$`));
      expect(consoleErrors).toEqual([]);
    },
  );
});
