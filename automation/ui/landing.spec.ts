import { expect, test } from '../fixtures/test';

// Spec 08 (plans and landing): the landing renders in every environment, including prod in pre-launch mode.
test.describe('landing', () => {
  test(
    'shows the hero, the legal links and no accessibility violations',
    { tag: ['@smoke', '@readonly'] },
    async ({ page, makeAxeBuilder, consoleErrors }) => {
      await page.goto('/');

      await expect(
        page.getByRole('heading', { level: 1, name: 'Los beneficios de tu pueblo, en tu celular' }),
      ).toBeVisible();
      const footer = page.getByRole('contentinfo');
      await expect(footer.getByRole('link', { name: 'Términos' })).toBeVisible();
      await expect(footer.getByRole('link', { name: 'Privacidad' })).toBeVisible();
      await expect(page).toHaveTitle('Club Libertador · Los beneficios de tu pueblo');
      expect((await makeAxeBuilder().analyze()).violations).toEqual([]);
      expect(consoleErrors).toEqual([]);
    },
  );
});
