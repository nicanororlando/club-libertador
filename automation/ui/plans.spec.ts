import { expect, test } from '../fixtures/test';

type Plan = { code: string; displayName: string; priceArs: number };

// Whole pesos, as the web shows plan prices (es-AR, for example "$ 5.900").
const price = new Intl.NumberFormat('es-AR', { style: 'currency', currency: 'ARS', maximumFractionDigits: 0 });

test.describe('plans page', () => {
  test(
    'lists the three plans with the prices of the API',
    { tag: ['@smoke', '@readonly', '@backend'] },
    async ({ page, request, env, makeAxeBuilder, consoleErrors }) => {
      const response = await request.get(`${env.api}/v1/plans`);
      expect(response.status()).toBe(200);
      const { content: plans } = (await response.json()) as { content: Plan[] };
      expect(plans).toHaveLength(3);

      await page.goto('/planes');

      await expect(page.getByRole('heading', { level: 1, name: 'Elegí tu plan' })).toBeVisible();
      for (const plan of plans) {
        const card = page
          .getByRole('listitem')
          .filter({ has: page.getByRole('heading', { level: 2, name: plan.displayName, exact: true }) });
        await expect(card).toBeVisible();
        await expect(card).toContainText(price.format(plan.priceArs));
        await expect(card.getByRole('button', { name: `Elegir plan ${plan.displayName}` })).toBeVisible();
      }
      expect((await makeAxeBuilder().analyze()).violations).toEqual([]);
      expect(consoleErrors).toEqual([]);
    },
  );
});
