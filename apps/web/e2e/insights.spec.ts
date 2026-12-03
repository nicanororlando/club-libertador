import { businessCopy } from '@/data/es-AR/business'
import { insightsCopy } from '@/data/es-AR/insights'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { paths } from '@/data/paths'
import { dateInputValue, shiftDate } from '@/lib/dates'
import {
  mockAdminBusinesses,
  mockBusiness,
  mockDevices,
  mockRedemptionStats,
  mockSubscriber,
  mockSubscription,
} from '@/mocks/data'
import type { MeResponse } from '@/services/api-types'

import { expect, test } from './fixtures'
import {
  adminMe,
  mockAdminApi,
  mockAdminCatalogApi,
  mockAdminRedemptionsApi,
  mockAuth0,
  mockBusinessApi,
  mockOwnerDevicesApi,
} from './mocks'

// A member with an active BUSINESS subscription (synthetic data).
const owner: MeResponse = {
  ...mockSubscriber,
  plan: 'BUSINESS',
  subscription: { ...mockSubscription, plan: 'BUSINESS' },
}

const devicesCopy = redemptionCopy.devices
const analytics = insightsCopy.analytics
const report = insightsCopy.admin

test.describe('owner', () => {
  test.beforeEach(async ({ page }) => {
    await mockBusinessApi(page, mockBusiness)
    await mockAuth0(page, owner)
  })

  test('sees the redemptions and views of the business', async ({ page, makeAxeBuilder }) => {
    await page.goto(paths.business)

    const section = page.getByRole('region', { name: analytics.title })
    await expect(section.getByText(analytics.today)).toBeVisible()
    await expect(section.getByRole('img', { name: /Gráfico de barras/ })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await section.getByText(analytics.showData).click()
    await expect(section.getByRole('table', { name: analytics.tableCaption })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('pairs a counter phone with a code and unpairs another', async ({
    page,
    makeAxeBuilder,
  }) => {
    const calls = await mockOwnerDevicesApi(page)
    await page.goto(paths.business)
    await page.getByRole('link', { name: businessCopy.summary.devices }).click()
    await expect(page.getByRole('heading', { level: 1, name: devicesCopy.title })).toBeVisible()
    const list = page.getByRole('list', { name: devicesCopy.listTitle })
    await expect(list.getByRole('listitem')).toHaveCount(mockDevices.length)

    await page.getByRole('button', { name: devicesCopy.pair }).click()

    await expect(page.getByText('K7QM-2XRD')).toBeVisible()
    await expect(
      page.getByText(new RegExp(`^${devicesCopy.expiresIn('')}\\d+:\\d\\d$`)),
    ).toBeVisible()
    expect(calls.codes).toBe(1)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    const device = mockDevices[1]!
    await page.getByRole('button', { name: devicesCopy.revokeLabel(device.name) }).click()
    const dialog = page.getByRole('dialog', { name: devicesCopy.revokeDialog.title(device.name) })
    await expect(dialog).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await dialog.getByRole('button', { name: devicesCopy.revokeDialog.confirm }).click()

    await expect(page.getByText(devicesCopy.revoked(device.name))).toBeVisible()
    await expect(list.getByRole('listitem')).toHaveCount(mockDevices.length - 1)
    expect(calls.revoked).toEqual([device.id])
  })
})

test.describe('admin redemptions', () => {
  test.beforeEach(async ({ page }) => {
    await mockAuth0(page, adminMe)
    await mockAdminApi(page)
  })

  test('shows the redemptions of today on the dashboard', async ({ page }) => {
    await page.goto(paths.admin)

    const card = page.getByRole('article').filter({
      has: page.getByRole('heading', { name: insightsCopy.stats.title }),
    })
    await expect(card.getByText(String(mockRedemptionStats.today), { exact: true })).toBeVisible()
  })

  test('filters the report by business and downloads it as CSV', async ({
    page,
    makeAxeBuilder,
  }) => {
    // The business picker searches the admin businesses.
    await mockAdminCatalogApi(page)
    const calls = await mockAdminRedemptionsApi(page)
    await page.goto(paths.adminRedemptions)

    const table = page.getByRole('table', { name: report.table.caption })
    await expect(table.getByRole('row')).toHaveCount(4)
    const to = dateInputValue(Date.now())
    await expect(page.getByLabel(report.to)).toHaveValue(to)
    await expect(page.getByLabel(report.from)).toHaveValue(shiftDate(to, { days: -6 }))
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    const shop = mockAdminBusinesses[0]!
    await page
      .getByRole('combobox', { name: report.businessFilter })
      .selectOption({ label: shop.name })
    await expect(table.getByRole('row')).toHaveCount(2)
    expect(calls.listQueries.at(-1)?.get('businessId')).toBe(shop.id)

    const download = page.waitForEvent('download')
    await page.getByRole('button', { name: report.download }).click()
    expect((await download).suggestedFilename()).toBe(
      `canjes-${shiftDate(to, { days: -6 })}-${to}.csv`,
    )
    await expect(page.getByText(report.downloaded)).toBeVisible()
    expect(calls.exportQueries.at(-1)?.get('businessId')).toBe(shop.id)
  })
})
