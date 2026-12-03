import { expect, test } from '../fixtures/test';

// Spec 10 (account and legal): the draft legal pages, reached from the footer.
const pages = [
  { link: 'Términos', path: '/terminos', title: 'Términos y condiciones' },
  { link: 'Privacidad', path: '/privacidad', title: 'Política de privacidad' },
] as const;

test.describe('legal pages', () => {
  for (const legal of pages) {
    test(
      `opens ${legal.path} from the footer`,
      { tag: ['@smoke', '@readonly'] },
      async ({ page, makeAxeBuilder, consoleErrors }) => {
        await page.goto('/');

        await page.getByRole('contentinfo').getByRole('link', { name: legal.link }).click();

        await expect(page).toHaveURL(legal.path);
        await expect(page.getByRole('heading', { level: 1, name: legal.title })).toBeVisible();
        expect((await makeAxeBuilder().analyze()).violations).toEqual([]);
        expect(consoleErrors).toEqual([]);
      },
    );
  }
});
