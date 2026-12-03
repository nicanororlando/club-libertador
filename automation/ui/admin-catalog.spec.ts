import { publish, tokenOf, visibility } from '../fixtures/counter';
import { axeBuilder, expect, test, type Page } from '../fixtures/test';

const dayMs = 24 * 60 * 60_000;

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

/** A date input value (YYYY-MM-DD) `days` from today in Buenos Aires, where the app shows and picks dates. */
function buenosAiresDate(days: number): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Argentina/Buenos_Aires' }).format(
    new Date(Date.now() + days * dayMs),
  );
}

/** The member's feed searched by `title` (what the search ignores: case and accents). */
function feedSearch(title: string): string {
  const key = title.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();
  return `/?q=${encodeURIComponent(key)}`;
}

// Spec 16 (admin catalog moderation), web task 2: `/admin/comercios` and `/admin/promociones` as the admin account
// (adminPage) on throwaway business owners; the member's feed is the automation member's (memberPage). Local and n2a.
test.describe('admin catalog moderation', () => {
  test(
    'finds a business, suspends it with a reason so its promotion leaves the feed, and reactivates it',
    { tag: ['@regression', '@backend'] },
    async ({ adminPage, adminRequest, dataFactory, memberPage }) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const { name } = owner.business;
      const title = `Moderada ${tokenOf(owner)}`;
      await publish(owner, title);
      await expect(async () => {
        await memberPage.goto(feedSearch(title));
        await expect(memberPage.getByRole('link', { name: title })).toBeVisible({ timeout: 5_000 });
      }).toPass(visibility);

      await adminPage.goto('/admin');
      await expect(adminPage.getByText('Promociones visibles')).toBeVisible();
      await adminPage.goto('/admin/comercios');
      await expect(adminPage.getByRole('heading', { level: 1, name: 'Comercios' })).toBeVisible();
      await adminPage.getByRole('searchbox', { name: 'Buscar por nombre' }).fill(name);
      await expect(adminPage.getByRole('rowheader')).toHaveCount(1);
      await expect(adminPage.getByRole('row').filter({ hasText: name }).getByText('Activo')).toBeVisible();
      await expectNoViolations(adminPage);

      await adminPage.getByRole('button', { name, exact: true }).click();
      const drawer = adminPage.getByRole('dialog', { name });
      await drawer.getByRole('button', { name: 'Suspender comercio' }).click();
      const suspend = adminPage.getByRole('dialog', { name: `¿Suspender ${name}?` });
      await suspend.getByRole('button', { name: 'Suspender', exact: true }).click();
      await expect(suspend.getByText('Escribí el motivo (hasta 200 caracteres).')).toBeVisible();
      await expectNoViolations(adminPage);
      await suspend.getByRole('textbox', { name: 'Motivo' }).fill('Auto: revisión de la promoción');
      await suspend.getByRole('button', { name: 'Suspender', exact: true }).click();

      await expect(suspend).toBeHidden();
      await expect(drawer.getByText('Suspendimos el comercio.')).toBeVisible();
      await expect(drawer.getByText('Auto: revisión de la promoción')).toBeVisible();
      await expect(drawer.getByRole('button', { name: 'Reactivar comercio' })).toBeVisible();
      await expectNoViolations(adminPage);
      // Hidden from members at once.
      await memberPage.goto(feedSearch(title));
      await expect(memberPage.getByText(/^No encontramos resultados para/)).toBeVisible();
      await expect(memberPage.getByRole('link', { name: title })).toHaveCount(0);

      await drawer.getByRole('button', { name: 'Reactivar comercio' }).click();
      const activate = adminPage.getByRole('dialog', { name: `¿Reactivar ${name}?` });
      await activate.getByRole('button', { name: 'Reactivar', exact: true }).click();
      await expect(drawer.getByText('Reactivamos el comercio.')).toBeVisible();
      await expect(drawer.getByRole('button', { name: 'Suspender comercio' })).toBeVisible();
      await expect(async () => {
        await memberPage.goto(feedSearch(title));
        await expect(memberPage.getByRole('link', { name: title })).toBeVisible({ timeout: 5_000 });
      }).toPass(visibility);
    },
  );

  test(
    'publishes a promotion on behalf of a business, which its owner sees as edited by the administration',
    { tag: ['@regression', '@backend'] },
    async ({ adminPage, adminRequest, dataFactory, pageAs }) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const { name } = owner.business;
      const title = `De la administración ${tokenOf(owner)}`;
      await adminPage.goto('/admin/promociones');
      await expect(adminPage.getByRole('heading', { level: 1, name: 'Promociones' })).toBeVisible();

      await adminPage.getByRole('button', { name: 'Nueva promoción' }).click();
      const dialog = adminPage.getByRole('dialog', { name: 'Nueva promoción' });
      await dialog.getByRole('button', { name: 'Publicar promoción' }).click();
      await expect(dialog.getByText('Elegí el comercio.')).toBeVisible();
      await expectNoViolations(adminPage);
      await dialog.getByRole('searchbox', { name: 'Buscar comercio' }).fill(name);
      const picker = dialog.getByRole('combobox', { name: 'Comercio' });
      await expect(picker.getByRole('option', { name, exact: true })).toBeAttached();
      await picker.selectOption({ label: name });
      await dialog.getByRole('textbox', { name: 'Título' }).fill(title);
      await dialog
        .getByRole('textbox', { name: 'Descripción' })
        .fill('Presentando la credencial del club. Publicada por la administración.');
      await dialog.getByLabel('Vence el', { exact: true }).fill(buenosAiresDate(30));
      await dialog.getByRole('button', { name: 'Publicar promoción' }).click();

      await expect(dialog).toBeHidden();
      await expect(adminPage.getByText('Publicamos la promoción.')).toBeVisible();
      await adminPage.getByRole('searchbox', { name: 'Buscar comercio' }).fill(name);
      const filter = adminPage.getByRole('combobox', { name: 'Comercio' });
      await expect(filter.getByRole('option', { name, exact: true })).toBeAttached();
      await filter.selectOption({ label: name });
      await expect(adminPage.getByRole('rowheader')).toHaveCount(1);
      const row = adminPage.getByRole('row').filter({ hasText: title });
      await expect(row.getByText('Editada por la administración')).toBeVisible();
      await expectNoViolations(adminPage);

      const ownerPage = await pageAs(owner);
      await ownerPage.goto('/comercio/promocion');
      await expect(ownerPage.getByText(title, { exact: true }).first()).toBeVisible();
      await expect(ownerPage.getByText('Editada por la administración')).toBeVisible();
      await expectNoViolations(ownerPage);

      await row.getByRole('button', { name: `Eliminar "${title}"` }).click();
      const remove = adminPage.getByRole('dialog', { name: `¿Eliminar "${title}"?` });
      await remove.getByRole('button', { name: 'Eliminar', exact: true }).click();
      await expect(adminPage.getByText('Eliminamos la promoción.')).toBeVisible();
      await expect(row.getByText('Eliminada')).toBeVisible();
    },
  );
});
