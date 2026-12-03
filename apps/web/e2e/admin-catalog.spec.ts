import { adminCopy } from '@/data/es-AR/admin'
import { adminCatalogCopy as copy } from '@/data/es-AR/adminCatalog'
import { promotionCopy, redemptionLimitLabels } from '@/data/es-AR/promotion'
import { paths } from '@/data/paths'
import { mockAdminBusinesses, mockCatalogStats } from '@/mocks/data'

import { expect, test } from './fixtures'
import { adminMe, mockAdminApi, mockAdminCatalogApi, mockAuth0 } from './mocks'

const bakery = mockAdminBusinesses[1]!

test.describe('admin catalog moderation', () => {
  test.beforeEach(async ({ page }) => {
    await mockAuth0(page, adminMe)
  })

  test('shows the catalog card on the dashboard', async ({ page }) => {
    await mockAdminApi(page)
    await page.goto(paths.admin)

    const card = page.getByRole('article').filter({ hasText: copy.stats.title })
    await expect(card.getByText(String(mockCatalogStats.visiblePromotions))).toBeVisible()
  })

  test('suspends a business with a reason and reactivates it', async ({ page, makeAxeBuilder }) => {
    const calls = await mockAdminCatalogApi(page)
    await page.goto(paths.adminBusinesses)
    await expect(page.getByRole('heading', { level: 1, name: copy.businesses.title })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('button', { name: bakery.name }).click()
    const drawer = page.getByRole('dialog', { name: bakery.name })
    await drawer.getByRole('button', { name: copy.businessDrawer.suspend }).click()
    const dialog = page.getByRole('dialog', { name: copy.suspendDialog.title(bakery.name) })
    await dialog.getByRole('button', { name: copy.suspendDialog.confirm }).click()
    await expect(dialog.getByText(copy.suspendDialog.reasonInvalid)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await dialog.getByLabel(copy.suspendDialog.reason).fill('Promoción engañosa')
    await dialog.getByRole('button', { name: copy.suspendDialog.confirm }).click()

    await expect(drawer.getByText(copy.suspendDialog.done)).toBeVisible()
    await expect(drawer.getByText('Promoción engañosa')).toBeVisible()
    expect(calls.suspensions).toEqual([{ reason: 'Promoción engañosa' }])

    await drawer.getByRole('button', { name: copy.businessDrawer.activate }).click()
    await page
      .getByRole('dialog', { name: copy.activateDialog.title(bakery.name) })
      .getByRole('button', { name: copy.activateDialog.confirm })
      .click()
    await expect(drawer.getByText(copy.activateDialog.done)).toBeVisible()
  })

  test('publishes a promotion on behalf of a business', async ({ page, makeAxeBuilder }) => {
    const calls = await mockAdminCatalogApi(page)
    await page.goto(paths.adminPromotions)
    await expect(page.getByRole('heading', { level: 1, name: copy.promotions.title })).toBeVisible()
    await expect(page.getByText(copy.promotions.editedByAdmin)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('button', { name: copy.promotions.create }).click()
    const dialog = page.getByRole('dialog', { name: copy.promotionDialog.createTitle })
    await dialog.getByRole('searchbox', { name: copy.businessPicker.search }).fill('pan')
    await dialog
      .getByRole('combobox', { name: copy.promotionDialog.business })
      .selectOption({ label: bakery.name })
    await dialog.getByLabel(promotionCopy.form.title).fill('3x2 en facturas')
    await dialog.getByLabel(promotionCopy.form.expiresAt).fill('2027-01-31')
    await dialog
      .getByRole('combobox', { name: promotionCopy.form.redemptionLimit })
      .selectOption({ label: redemptionLimitLabels.ONCE_PER_PROMOTION })
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await dialog.getByRole('button', { name: copy.promotionDialog.publish }).click()

    await expect(page.getByText(copy.promotionDialog.published)).toBeVisible()
    await expect(page.getByRole('rowheader', { name: '3x2 en facturas' })).toBeVisible()
    expect(calls.created).toEqual([
      expect.objectContaining({
        businessId: bakery.id,
        title: '3x2 en facturas',
        redemptionLimit: 'ONCE_PER_PROMOTION',
      }),
    ])
  })

  test('moves between the catalog sections from the admin navigation', async ({
    page,
    isMobile,
  }) => {
    await mockAdminApi(page)
    await mockAdminCatalogApi(page)
    await page.goto(paths.admin)

    if (isMobile) await page.getByText(adminCopy.navigation.menu).click()
    const navigation = page.getByRole('navigation', {
      name: isMobile ? adminCopy.navigation.menu : adminCopy.navigation.label,
    })
    await navigation.getByRole('link', { name: copy.promotions.title }).click()

    await expect(page).toHaveURL(paths.adminPromotions)
  })
})
