import { solidPng } from '../data/images';
import { axeBuilder, expect, test, trackConsoleErrors, type Page } from '../fixtures/test';

const dayMs = 24 * 60 * 60_000;
// GET /businesses/me/promotion answers 404 promotion_not_found until the owner publishes one; the browser logs it.
const noPromotionYet = [{ path: '/api/v1/businesses/me/promotion', status: 404 }];
// The owner's entitlement reaches the feed a few seconds later (members events through the outbox).
const visibility = { timeout: 30_000 };

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

/** A date input value (YYYY-MM-DD) `days` from today in Buenos Aires, where the app shows and picks dates. */
function buenosAiresDate(days: number): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Argentina/Buenos_Aires' }).format(
    new Date(Date.now() + days * dayMs),
  );
}

// Spec 14 (promotion publishing), web task 3: `/comercio/promocion` on a throwaway business owner (complimentary
// BUSINESS access, a registered business). The photo is a generated 4:3 PNG that the owner crops to 16:9 in the
// browser; locally it uploads to the API's own media store (DEC-010), elsewhere to Cloudinary. The suspended state uses
// the admin API (spec 16) until its pages land.
test.describe('promotion publishing', () => {
  test(
    'publishes a promotion with a photo cropped to 16:9, finds it in the feed and deletes it',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, pageAs, env }) => {
      // A long flow that also waits for the owner's access to reach the feed.
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      const title = `2x1 en cafés ${owner.displayName.slice('Auto '.length)}`;
      const page = await pageAs(owner);
      const consoleErrors = trackConsoleErrors(page, env, noPromotionYet);
      await page.goto('/comercio');

      await page.getByRole('link', { name: 'Mi promoción' }).click();
      await expect(page).toHaveURL(/\/comercio\/promocion$/);
      await expect(page.getByRole('heading', { level: 1, name: 'Mi promoción' })).toBeVisible();
      await expect(page.getByRole('heading', { name: 'Todavía no tenés una promoción activa' })).toBeVisible();
      await expectNoViolations(page);

      await page.getByRole('button', { name: 'Crear promoción' }).click();
      const publish = page.getByRole('button', { name: 'Publicar promoción' });
      await publish.click();
      await expect(page.getByRole('textbox', { name: 'Título' })).toBeFocused();
      await expect(page.getByText('Elegí una foto para tu promoción.')).toBeVisible();
      await expectNoViolations(page);

      await page.getByRole('textbox', { name: 'Título' }).fill(title);
      await page
        .getByRole('textbox', { name: 'Descripción' })
        .fill('Presentando la credencial del club, de lunes a viernes.');
      await page.getByLabel('Vence el', { exact: true }).fill(buenosAiresDate(30));
      await page.getByLabel('Foto', { exact: true }).setInputFiles({
        name: 'promocion.png',
        mimeType: 'image/png',
        buffer: solidPng(1600, 1200, [217, 119, 6]),
      });
      const cropper = page.getByRole('region', { name: 'Recortá la foto' });
      await expect(cropper.getByRole('group', { name: 'Área de recorte' })).toBeVisible();
      await expectNoViolations(page);
      await cropper.getByRole('button', { name: 'Usar este recorte' }).click();
      await expect(cropper).toBeHidden();
      const preview = page.getByRole('region', { name: 'Así la ven los socios' });
      await expect(preview.getByRole('heading', { name: title })).toBeVisible();
      // The crop is 16:9 at the photo's full width (decorative images, alt="", have the presentation role).
      await expect(preview.getByRole('presentation')).toHaveJSProperty('naturalWidth', 1600);
      await expect(preview.getByRole('presentation')).toHaveJSProperty('naturalHeight', 900);

      await publish.click();

      await expect(page.getByText('Publicamos tu promoción.')).toBeVisible();
      await expect(page.getByText('Activa', { exact: true })).toBeVisible();
      await expect(page.getByText(title, { exact: true }).first()).toBeVisible();
      await expect(page.getByText('Tu promoción no tiene foto')).toHaveCount(0);
      const published = page.getByRole('region', { name: 'Así la ven los socios' }).getByRole('presentation');
      await expect(published).toHaveJSProperty('complete', true);
      expect(
        await published.evaluate((image: HTMLImageElement) => image.naturalWidth / image.naturalHeight),
      ).toBeCloseTo(16 / 9, 2);
      await expectNoViolations(page);

      // The owner's BUSINESS plan browses the feed too: the new card, with its photo, found by its title.
      await expect(async () => {
        await page.goto(`/?q=${encodeURIComponent(title)}`);
        await expect(page.getByRole('link', { name: title })).toBeVisible({ timeout: 5_000 });
      }).toPass(visibility);
      await expect(page.getByRole('article').filter({ hasText: title }).getByRole('presentation')).toBeVisible();

      await page.goto('/comercio/promocion');
      await page.getByRole('button', { name: 'Eliminar promoción' }).click();
      const dialog = page.getByRole('dialog', { name: '¿Eliminar tu promoción?' });
      await expect(dialog).toBeVisible();
      await expectNoViolations(page);
      await dialog.getByRole('button', { name: 'Eliminar', exact: true }).click();

      await expect(page.getByText('Eliminamos tu promoción.')).toBeVisible();
      await expect(page.getByRole('heading', { name: 'Todavía no tenés una promoción activa' })).toBeVisible();
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'edits the promotion, and only shows it while the club suspends the business',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, pageAs, env }) => {
      const owner = await dataFactory.businessOwner(adminRequest);
      const token = owner.displayName.slice('Auto '.length);
      const published = await owner.request.post('v1/businesses/me/promotion', {
        data: {
          title: `Postre de regalo ${token}`,
          description: 'Con cualquier almuerzo, mostrando la credencial del club.',
          expiresAt: new Date(Date.now() + 30 * dayMs).toISOString(),
        },
      });
      expect(published.status()).toBe(201);
      const page = await pageAs(owner);
      const consoleErrors = trackConsoleErrors(page, env);
      await page.goto('/comercio/promocion');

      await expect(page.getByText(`Postre de regalo ${token}`, { exact: true }).first()).toBeVisible();
      await expect(
        page.getByText('Tu promoción no tiene foto: agregala para que se destaque en el inicio.'),
      ).toBeVisible();
      await page.getByRole('button', { name: 'Editar promoción' }).click();
      const titleField = page.getByRole('textbox', { name: 'Título' });
      await expect(titleField).toHaveValue(`Postre de regalo ${token}`);
      await titleField.fill(`Café y postre de regalo ${token}`);
      await page.getByRole('button', { name: 'Guardar cambios' }).click();
      await expect(page.getByText('Guardamos los cambios.')).toBeVisible();
      await expect(page.getByText(`Café y postre de regalo ${token}`, { exact: true }).first()).toBeVisible();

      // Suspension comes from the admin API (spec 16); the owner keeps seeing the promotion but can't change it.
      const suspended = await adminRequest.post(`v1/admin/businesses/${owner.business.id}/suspend`, {
        data: { reason: 'Auto: revisión de la promoción' },
      });
      expect(suspended.status()).toBe(200);
      await page.reload();
      await expect(
        page.getByText('El club suspendió tu comercio: tu promoción no se muestra y no se puede editar.'),
      ).toBeVisible();
      await expect(page.getByText(`Café y postre de regalo ${token}`, { exact: true }).first()).toBeVisible();
      await expect(page.getByRole('button', { name: 'Editar promoción' })).toHaveCount(0);
      await expect(page.getByRole('button', { name: 'Eliminar promoción' })).toHaveCount(0);
      await expectNoViolations(page);
      expect((await adminRequest.post(`v1/admin/businesses/${owner.business.id}/activate`)).status()).toBe(200);
      expect(consoleErrors).toEqual([]);
    },
  );
});
