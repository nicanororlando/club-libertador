import { axeBuilder, expect, test, type Page } from '../fixtures/test';

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

// Spec 11 (admin members): the admin area as the admin account (adminPage), on a throwaway member.
test.describe('admin members', () => {
  test(
    'shows the dashboard with no accessibility violations',
    { tag: ['@regression', '@backend'] },
    async ({ adminPage }) => {
      await adminPage.goto('/admin');

      await expect(adminPage.getByRole('heading', { level: 1, name: 'Resumen' })).toBeVisible();
      await expect(adminPage.getByText('Registrados')).toBeVisible();
      await expectNoViolations(adminPage);
    },
  );

  test(
    'finds a member, grants and ends complimentary access',
    { tag: ['@regression', '@backend'] },
    async ({ adminPage, dataFactory }) => {
      const member = await dataFactory.member();
      await adminPage.goto('/admin/socios');
      await expect(adminPage.getByRole('heading', { level: 1, name: 'Socios' })).toBeVisible();

      await adminPage.getByRole('searchbox', { name: 'Buscar por nombre o email' }).fill(member.email);

      await expect(adminPage.getByRole('rowheader')).toHaveCount(1);
      await expect(adminPage.getByRole('row').filter({ hasText: member.email })).toBeVisible();
      await expectNoViolations(adminPage);
      await adminPage.getByRole('button', { name: member.displayName, exact: true }).click();
      const drawer = adminPage.getByRole('dialog', { name: member.displayName });
      await expect(drawer.getByText('Sin acceso de cortesía.')).toBeVisible();
      await expectNoViolations(adminPage);

      await drawer.getByRole('button', { name: 'Dar cortesía' }).click();
      const grant = adminPage.getByRole('dialog', { name: `Acceso de cortesía para ${member.displayName}` });
      await grant.getByLabel('Plan').selectOption('CUSTOMER');
      await expectNoViolations(adminPage);
      await grant.getByRole('button', { name: 'Dar cortesía' }).click();

      await expect(drawer.getByText('Listo, el socio tiene acceso de cortesía.')).toBeVisible();
      await expect(grant).toBeHidden();
      await drawer.getByRole('button', { name: 'Terminar cortesía' }).click();
      const end = adminPage.getByRole('dialog', { name: `¿Terminar la cortesía de ${member.displayName}?` });
      await end.getByRole('button', { name: 'Terminar cortesía' }).click();

      await expect(drawer.getByText('La cortesía terminó.')).toBeVisible();
      await expect(drawer.getByText('Sin acceso de cortesía.')).toBeVisible();
    },
  );
});
