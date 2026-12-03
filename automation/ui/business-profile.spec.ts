import type { SyntheticMember } from '../fixtures/dataFactory';
import { axeBuilder, expect, test, trackConsoleErrors, type Page } from '../fixtures/test';

type Category = { id: string; name: string };

const weekdays = ['Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes'];
// GET /businesses/me answers 404 business_not_found until the member registers one (spec 13); the browser logs it.
const noBusinessYet = [{ path: '/api/v1/businesses/me', status: 404 }];

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

async function firstCategory(member: SyntheticMember): Promise<Category> {
  const response = await member.request.get('v1/categories');
  expect(response.status()).toBe(200);
  const [category] = ((await response.json()) as { content: Category[] }).content;
  expect(category, 'a category (seed data)').toBeDefined();
  return category as Category;
}

function dayHours(page: Page, day: string) {
  return page.getByRole('textbox', { name: day, exact: true });
}

// Spec 13 (business profile), web task 3: `/comercio`, `/comercio/registro`, `/comercio/perfil` and "Mi comercio". The
// API rules are covered by api/business.spec.ts.
test.describe('business profile', () => {
  test(
    'registers the business from "Mi comercio" and edits its profile',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, pageAs, env }) => {
      const member = await dataFactory.member();
      await dataFactory.complimentary(adminRequest, member, 'BUSINESS');
      const category = await firstCategory(member);
      const name = `Comercio ${member.displayName}`;
      const page = await pageAs(member);
      const consoleErrors = trackConsoleErrors(page, env, noBusinessYet);
      await page.goto('/');

      await page.getByRole('link', { name: 'Mi comercio' }).click();
      await expect(page).toHaveURL(/\/comercio$/);
      await expect(page.getByRole('heading', { level: 1, name: 'Mi comercio' })).toBeVisible();
      await expect(page.getByRole('heading', { level: 2, name: 'Registrá tu comercio' })).toBeVisible();
      await expectNoViolations(page);
      await page.getByRole('link', { name: 'Registrar mi comercio' }).click();

      await expect(page).toHaveURL(/\/comercio\/registro$/);
      await expect(page.getByRole('heading', { level: 1, name: 'Registrá tu comercio' })).toBeVisible();
      const submit = page.getByRole('button', { name: 'Registrar comercio' });
      await submit.click();
      await expect(page.getByText('Elegí un rubro.')).toBeVisible();
      await expect(page.getByRole('textbox', { name: 'Nombre del comercio' })).toBeFocused();
      await expectNoViolations(page);

      await page.getByRole('textbox', { name: 'Nombre del comercio' }).fill(name);
      await page.getByRole('combobox', { name: 'Rubro' }).selectOption({ label: category.name });
      await page.getByRole('textbox', { name: 'Dirección' }).fill('Av. San Martín 123, Libertador San Martín');
      await page.getByRole('textbox', { name: 'Teléfono' }).fill('llamar al local');
      for (const day of weekdays) {
        await dayHours(page, day).fill('9 a 13 y 17 a 21');
      }
      await dayHours(page, 'Sábado').fill('9 a 13');
      await page.getByRole('checkbox', { name: 'Domingo cerrado' }).check();
      await expect(dayHours(page, 'Domingo')).toBeDisabled();
      await submit.click();
      await expect(page.getByText(/^Escribí un teléfono de hasta \d+ caracteres/)).toBeVisible();
      await expect(page.getByRole('textbox', { name: 'Teléfono' })).toBeFocused();

      await page.getByRole('textbox', { name: 'Teléfono' }).fill('+54 343 491-0000');
      await submit.click();

      await expect(page).toHaveURL(/\/comercio$/);
      await expect(page.getByText('Registramos tu comercio.')).toBeVisible();
      await expect(page.getByRole('heading', { level: 2, name })).toBeVisible();
      await expect(page.getByText('Visible para los socios')).toBeVisible();
      await expect(page.getByText(category.name, { exact: true })).toBeVisible();
      await expect(page.getByText('+54 343 491-0000')).toBeVisible();
      await expectNoViolations(page);
      await page.getByRole('link', { name: 'Editar perfil' }).click();

      await expect(page).toHaveURL(/\/comercio\/perfil$/);
      await expect(page.getByRole('heading', { level: 1, name: 'Perfil del comercio' })).toBeVisible();
      const address = page.getByRole('textbox', { name: 'Dirección' });
      await expect(address).toHaveValue('Av. San Martín 123, Libertador San Martín');
      await expect(page.getByRole('checkbox', { name: 'Domingo cerrado' })).toBeChecked();
      await expectNoViolations(page);
      await address.fill('Calle 25 de Mayo 45');
      await page.getByRole('button', { name: 'Guardar cambios' }).click();
      await expect(page.getByText('Guardamos los cambios.')).toBeVisible();

      await page.getByRole('link', { name: 'Volver a Mi comercio' }).click();
      await expect(page).toHaveURL(/\/comercio$/);
      await expect(page.getByText('Calle 25 de Mayo 45')).toBeVisible();
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'asks a member without a business plan to change plan',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ memberPage, memberRequest, env }) => {
      const me = await memberRequest.get('v1/users/me');
      const { plan } = ((await me.json()) as { content: { plan: string | null } }).content;
      test.skip(plan === 'BUSINESS' || plan === 'PREMIUM', `The automation member of ${env.name} has a business plan`);
      const consoleErrors = trackConsoleErrors(memberPage, env, noBusinessYet);

      await memberPage.goto('/comercio');

      await expect(memberPage.getByRole('heading', { level: 1, name: 'Mi comercio' })).toBeVisible();
      await expect(memberPage.getByRole('heading', { level: 2, name: 'Sumá tu comercio al club' })).toBeVisible();
      await expect(memberPage.getByRole('main').getByRole('link', { name: 'Ver planes' })).toHaveAttribute(
        'href',
        '/planes',
      );
      await expect(memberPage.getByRole('link', { name: 'Mi comercio' })).toHaveCount(0);
      await expectNoViolations(memberPage);
      expect(consoleErrors).toEqual([]);
    },
  );
});
