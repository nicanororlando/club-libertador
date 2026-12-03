import { adminCopy } from '@/data/es-AR/admin'
import { adminCategoriesCopy as categoriesCopy } from '@/data/es-AR/adminCategories'
import { paths } from '@/data/paths'
import { mockCategories, mockMe, mockMemberStats } from '@/mocks/data'

import { expect, test } from './fixtures'
import { adminMe, mockAdminApi, mockAuth0, mockCategoriesApi } from './mocks'

const membersCopy = adminCopy.members
const drawerCopy = adminCopy.drawer

test.describe('admin area', () => {
  test('sends members who are not admins home', async ({ page }) => {
    await mockAuth0(page, mockMe)
    await page.goto(paths.admin)

    await expect(page).toHaveURL(paths.home)
  })

  test('shows the dashboard and moves to the members section', async ({
    page,
    isMobile,
    makeAxeBuilder,
  }) => {
    await mockAuth0(page, adminMe)
    await mockAdminApi(page)
    await page.goto(paths.admin)

    await expect(
      page.getByRole('heading', { level: 1, name: adminCopy.dashboard.title }),
    ).toBeVisible()
    await expect(page.getByText(String(mockMemberStats.totalMembers))).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    if (isMobile) await page.getByText(adminCopy.navigation.menu).click()
    const navigation = page.getByRole('navigation', {
      name: isMobile ? adminCopy.navigation.menu : adminCopy.navigation.label,
    })
    await navigation.getByRole('link', { name: membersCopy.title }).click()

    await expect(page).toHaveURL(paths.adminMembers)
    await expect(page.getByRole('heading', { level: 1, name: membersCopy.title })).toBeVisible()
  })

  test.describe('when the stats fail', () => {
    // The failed request, and the card's error boundary reporting it.
    test.use({ allowedConsoleErrors: [/status of 500|Request failed with status 500/] })

    test('keeps the page and shows the card error', async ({ page, makeAxeBuilder }) => {
      await mockAuth0(page, adminMe)
      await mockAdminApi(page, 500)
      await page.goto(paths.admin)

      await expect(page.getByRole('alert')).toContainText(adminCopy.dashboard.cardError)
      await expect(
        page.getByRole('heading', { level: 1, name: adminCopy.dashboard.title }),
      ).toBeVisible()
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    })
  })
})

test.describe('admin categories', () => {
  // The refused deletion (409) is logged by the browser.
  test.use({ allowedConsoleErrors: [/status of 409/] })

  test.beforeEach(async ({ page }) => {
    await mockAuth0(page, adminMe)
  })

  test('adds, moves and renames a category, and keeps one in use', async ({
    page,
    makeAxeBuilder,
  }) => {
    const calls = await mockCategoriesApi(page)
    await page.goto(paths.adminCategories)
    const rows = page.getByRole('rowheader')
    await expect(rows).toHaveText(mockCategories.map((category) => category.name))
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('button', { name: categoriesCopy.create }).click()
    const createDialog = page.getByRole('dialog', { name: categoriesCopy.createDialog.title })
    await expect(
      createDialog.getByRole('button', { name: categoriesCopy.form.cancel }),
    ).toBeFocused()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await createDialog.getByLabel(categoriesCopy.form.name).fill('Mascotas')
    await createDialog.getByRole('button', { name: categoriesCopy.createDialog.submit }).click()
    await expect(page.getByText(categoriesCopy.createDialog.done('Mascotas'))).toBeVisible()
    await expect(rows.last()).toHaveText('Mascotas')

    await page.getByRole('button', { name: categoriesCopy.actions.moveUp('Mascotas') }).click()
    await expect(page.getByText(categoriesCopy.actions.moved('Mascotas'))).toBeVisible()
    await expect(rows.nth(mockCategories.length - 1)).toHaveText('Mascotas')

    await page.getByRole('button', { name: categoriesCopy.actions.edit('Mascotas') }).click()
    const editDialog = page.getByRole('dialog', {
      name: categoriesCopy.editDialog.title('Mascotas'),
    })
    await editDialog.getByLabel(categoriesCopy.form.name).fill('Mascotas y veterinarias')
    await editDialog.getByRole('button', { name: categoriesCopy.editDialog.submit }).click()
    await expect(rows.nth(mockCategories.length - 1)).toHaveText('Mascotas y veterinarias')

    const inUse = mockCategories[0]?.name ?? ''
    await page.getByRole('button', { name: categoriesCopy.actions.delete(inUse) }).click()
    const deleteDialog = page.getByRole('dialog', {
      name: categoriesCopy.deleteDialog.title(inUse),
    })
    await deleteDialog.getByRole('button', { name: categoriesCopy.deleteDialog.confirm }).click()
    await expect(deleteDialog.getByRole('alert')).toHaveText(categoriesCopy.errors.category_in_use)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await page.keyboard.press('Escape')
    await expect(deleteDialog).toBeHidden()
    await expect(rows.first()).toHaveText(inUse)
    expect(calls.writes.map(({ method }) => method)).toEqual([
      'POST',
      'PUT',
      'PUT',
      'PUT',
      'DELETE',
    ])
  })
})

test.describe('admin members', () => {
  test.use({ allowedConsoleErrors: [/status of 409/] })

  test.beforeEach(async ({ page }) => {
    await mockAuth0(page, adminMe)
  })

  test('finds a member and grants complimentary access', async ({ page, makeAxeBuilder }) => {
    const calls = await mockAdminApi(page)
    await page.goto(paths.adminMembers)
    await expect(page.getByRole('rowheader', { name: /Carla Gómez/ })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('searchbox', { name: membersCopy.searchLabel }).fill('ana')

    await expect(page.getByRole('rowheader')).toHaveCount(1)
    expect(calls.listQueries.at(-1)?.get('q')).toBe('ana')
    await page.getByRole('button', { name: mockMe.displayName }).click()
    const drawer = page.getByRole('dialog', { name: mockMe.displayName })
    await expect(drawer.getByRole('heading', { name: drawerCopy.account })).toBeVisible()
    await expect(drawer.getByRole('button', { name: drawerCopy.close })).toBeFocused()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await drawer.getByRole('button', { name: drawerCopy.grant }).click()
    const dialog = page.getByRole('dialog', {
      name: adminCopy.grantDialog.title(mockMe.displayName),
    })
    await expect(dialog.getByRole('button', { name: adminCopy.grantDialog.cancel })).toBeFocused()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await dialog.getByLabel(adminCopy.grantDialog.plan).selectOption('BUSINESS')
    await dialog.getByRole('button', { name: adminCopy.grantDialog.submit }).click()

    await expect(drawer.getByText(adminCopy.grantDialog.done)).toBeVisible()
    await expect(dialog).toBeHidden()
    expect(calls.complimentary).toEqual([{ months: 3, plan: 'BUSINESS' }])

    await page.keyboard.press('Escape')
    await expect(drawer).toBeHidden()
    await expect(page.getByRole('button', { name: mockMe.displayName })).toBeFocused()
  })

  test('explains that admins cannot revoke their own role', async ({ page, makeAxeBuilder }) => {
    await mockAdminApi(page)
    await page.goto(paths.adminMembers)

    // Exact: the header's profile button also has the admin's name.
    await page.getByRole('button', { name: adminMe.displayName, exact: true }).click()
    const drawer = page.getByRole('dialog', { name: adminMe.displayName })
    await drawer.getByRole('button', { name: drawerCopy.removeAdmin }).click()
    const dialog = page.getByRole('dialog', {
      name: adminCopy.revokeAdminDialog.title(adminMe.displayName),
    })
    await dialog.getByRole('button', { name: adminCopy.revokeAdminDialog.confirm }).click()

    await expect(dialog.getByRole('alert')).toHaveText(adminCopy.errors.cannot_revoke_own_admin)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })
})
