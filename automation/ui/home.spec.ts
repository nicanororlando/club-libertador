import { expect, test } from '../fixtures/test';

test.describe('home', () => {
  test(
    'renders its main heading without errors',
    { tag: ['@smoke', '@readonly'] },
    async ({ page, makeAxeBuilder, consoleErrors }) => {
      await page.goto('/');

      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
      const { violations } = await makeAxeBuilder().analyze();
      expect(violations).toEqual([]);
      expect(consoleErrors).toEqual([]);
    },
  );
});
