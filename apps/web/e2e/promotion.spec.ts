import { businessCopy } from '@/data/es-AR/business'
import { promotionCopy, redemptionLimitBadges, redemptionLimitLabels } from '@/data/es-AR/promotion'
import { paths } from '@/data/paths'
import { dateInputValue, shiftDate } from '@/lib/dates'
import { mockBusiness, mockOwnPromotion, mockSubscriber, mockSubscription } from '@/mocks/data'
import type { MeResponse } from '@/services/api-types'

import { expect, test } from './fixtures'
import { solidPng } from './images'
import { mockAuth0, mockBusinessApi, mockPromotionApi } from './mocks'

const form = promotionCopy.form

// A member with an active BUSINESS subscription (synthetic data).
const owner: MeResponse = {
  ...mockSubscriber,
  plan: 'BUSINESS',
  subscription: { ...mockSubscription, plan: 'BUSINESS' },
}

// JPEG files start with the SOI marker and a segment marker.
const JPEG_MAGIC = Buffer.from([0xff, 0xd8, 0xff])

test.describe('promotion publishing', () => {
  // GET /businesses/me/promotion answers 404 until the owner publishes one.
  test.use({ allowedConsoleErrors: [/status of 404/] })

  test('publishes a promotion with a photo cropped to 16:9', async ({ page, makeAxeBuilder }) => {
    await mockBusinessApi(page, mockBusiness)
    const calls = await mockPromotionApi(page)
    await mockAuth0(page, owner)
    await page.goto(paths.business)
    await page.getByRole('link', { name: businessCopy.summary.promotion }).click()
    await expect(page.getByRole('heading', { level: 1, name: promotionCopy.title })).toBeVisible()

    await page.getByRole('button', { name: promotionCopy.empty.action }).click()
    await page.getByRole('button', { name: form.publish }).click()
    await expect(page.getByLabel(form.title)).toBeFocused()
    await expect(page.getByText(form.imageRequired)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    const expiresOn = shiftDate(dateInputValue(Date.now()), { days: 30 })
    await page.getByLabel(form.title).fill('20% en panificados')
    await page.getByLabel(form.description).fill('De lunes a viernes.')
    await page.getByLabel(form.expiresAt).fill(expiresOn)
    await page
      .getByRole('combobox', { name: form.redemptionLimit })
      .selectOption({ label: redemptionLimitLabels.ONCE_PER_DAY })
    await page.getByLabel(form.image).setInputFiles({
      name: 'foto.png',
      mimeType: 'image/png',
      buffer: solidPng(1600, 1200),
    })
    const cropper = page.getByRole('region', { name: promotionCopy.crop.title })
    await expect(cropper).toBeVisible()
    await expect(cropper.locator('img')).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await cropper.getByRole('button', { name: promotionCopy.crop.confirm }).click()
    await expect(cropper).toBeHidden()
    const preview = page.getByRole('region', { name: form.preview })
    await expect(preview.getByRole('heading', { name: '20% en panificados' })).toBeVisible()
    await expect(preview.locator('img')).toHaveJSProperty('naturalWidth', 1600)
    await expect(preview.locator('img')).toHaveJSProperty('naturalHeight', 900)

    await page.getByRole('button', { name: form.publish }).click()

    await expect(page.getByText(promotionCopy.upload.published)).toBeVisible()
    await expect(page.getByRole('button', { name: promotionCopy.active.edit })).toBeVisible()
    expect(calls.writes).toEqual([
      {
        method: 'POST',
        body: {
          title: '20% en panificados',
          description: 'De lunes a viernes.',
          expiresAt: new Date(`${expiresOn}T23:59:59-03:00`).toISOString(),
          redemptionLimit: 'ONCE_PER_DAY',
        },
      },
    ])
    await expect(page.getByText(redemptionLimitBadges.ONCE_PER_DAY)).toBeVisible()
    expect(calls.uploads).toHaveLength(1)
    expect(calls.uploads[0]?.includes(Buffer.from('name="file"'))).toBe(true)
    expect(calls.uploads[0]?.includes(JPEG_MAGIC)).toBe(true)
    expect(calls.confirmed).toHaveLength(1)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('deletes the active promotion after confirming', async ({ page, makeAxeBuilder }) => {
    await mockBusinessApi(page, mockBusiness)
    const calls = await mockPromotionApi(page, mockOwnPromotion)
    await mockAuth0(page, owner)
    await page.goto(paths.businessPromotion)
    await expect(page.getByText(promotionCopy.oneActive)).toBeVisible()

    await page.getByRole('button', { name: promotionCopy.active.delete }).click()
    const dialog = page.getByRole('dialog', { name: promotionCopy.deleteDialog.title })
    await expect(dialog).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await dialog.getByRole('button', { name: promotionCopy.deleteDialog.confirm }).click()

    await expect(page.getByText(promotionCopy.deleteDialog.done)).toBeVisible()
    await expect(page.getByText(promotionCopy.empty.title)).toBeVisible()
    expect(calls.writes).toEqual([{ method: 'DELETE' }])
  })
})
