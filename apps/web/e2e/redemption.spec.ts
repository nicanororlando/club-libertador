import { redemptionCopy as copy } from '@/data/es-AR/redemption'
import { paths, redeemPath } from '@/data/paths'
import { mockCurrentDevice, mockRedemptionResult } from '@/mocks/data'

import { expect, test } from './fixtures'
import { mockCounterApi } from './mocks'

const token = 'v1.e2eToken1.1796223645.c2lnbmF0dXJl'
const member = mockRedemptionResult()

test.describe('counter redemption', () => {
  test('a paired phone that scans the QR shows the member and the promotion in green', async ({
    page,
    makeAxeBuilder,
  }) => {
    const calls = await mockCounterApi(page)
    await page.goto(redeemPath(token))

    await expect(
      page.getByRole('heading', { level: 1, name: copy.result.successTitle }),
    ).toBeVisible()
    await expect(page.getByText(member.memberDisplayName)).toBeVisible()
    await expect(page.getByText(member.promotionTitle)).toBeVisible()
    // The token leaves the address bar once it was sent.
    await expect(page).toHaveURL(paths.counter)
    await expect(page.getByRole('banner')).toHaveCount(0)
    expect(calls.redemptions).toEqual([{ token }])
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('link', { name: copy.result.done }).click()
    await expect(
      page.getByRole('heading', { level: 1, name: mockCurrentDevice.businessName }),
    ).toBeVisible()
  })

  test.describe('when the credential is refused', () => {
    test.use({ allowedConsoleErrors: [/status of 4(01|22)/] })

    test('a used QR shows red with what happened', async ({ page, makeAxeBuilder }) => {
      await mockCounterApi(page, { redemption: { status: 422, code: 'credential_used' } })
      await page.goto(redeemPath(token))

      await expect(
        page.getByRole('heading', { level: 1, name: copy.errors.credential_used.title }),
      ).toBeVisible()
      await expect(page.getByText(member.memberDisplayName)).toHaveCount(0)
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    })

    test('a member over the promotion limit sees it in red', async ({ page }) => {
      await mockCounterApi(page, {
        redemption: {
          status: 422,
          code: 'redemption_limit_reached',
          detail: { limit: 'ONCE_PER_DAY' },
        },
      })
      await page.goto(redeemPath(token))

      await expect(
        page.getByRole('heading', { level: 1, name: copy.limitReached.ONCE_PER_DAY.title }),
      ).toBeVisible()
    })

    test('an unpaired phone learns nothing about the member and can be paired', async ({
      page,
      makeAxeBuilder,
    }) => {
      const calls = await mockCounterApi(page, { paired: false })
      await page.goto(redeemPath(token))

      await expect(
        page.getByRole('heading', { level: 1, name: copy.errors.device_not_paired.title }),
      ).toBeVisible()
      await expect(page.getByText(member.memberDisplayName)).toHaveCount(0)
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])

      await page.getByRole('link', { name: copy.result.pairDevice }).click()
      await expect(page.getByRole('heading', { level: 1, name: copy.pairing.title })).toBeVisible()
      await page.getByRole('button', { name: copy.pairing.submit }).click()
      await expect(page.getByText(copy.pairing.codeInvalid)).toBeVisible()
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
      await page.getByRole('textbox', { name: copy.pairing.code }).fill('k7qm-2xrd')
      await page.getByRole('textbox', { name: copy.pairing.name }).fill('Caja 2')
      await page.getByRole('button', { name: copy.pairing.submit }).click()

      await expect(page).toHaveURL(paths.counter)
      await expect(page.getByText(copy.pairing.done(mockCurrentDevice.businessName))).toBeVisible()
      expect(calls.pairings).toEqual([{ code: 'K7QM-2XRD', name: 'Caja 2' }])
    })
  })
})

test.describe('counter', () => {
  test('redeems the two words and goes back to the form', async ({ page, makeAxeBuilder }) => {
    const calls = await mockCounterApi(page)
    await page.goto(paths.counter)
    await expect(
      page.getByRole('heading', { level: 1, name: mockCurrentDevice.businessName }),
    ).toBeVisible()
    await expect(page.getByRole('heading', { name: copy.counter.scanTitle })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('textbox', { name: copy.counter.firstWord }).fill('Manzana')
    await page.getByRole('textbox', { name: copy.counter.secondWord }).fill('dorada')
    await page.getByRole('button', { name: copy.counter.verify }).click()

    await expect(
      page.getByRole('heading', { level: 1, name: copy.result.successTitle }),
    ).toBeFocused()
    expect(calls.redemptions).toEqual([{ words: ['manzana', 'dorada'] }])
    await page.getByRole('button', { name: copy.result.done }).click()
    await expect(page.getByRole('textbox', { name: copy.counter.firstWord })).toHaveValue('')
  })

  test.describe('with errors', () => {
    test.use({ allowedConsoleErrors: [/status of 4(01|29)/] })

    test('shows the word lockout in red', async ({ page, makeAxeBuilder }) => {
      await mockCounterApi(page, { redemption: { status: 429, code: 'device_locked' } })
      await page.goto(paths.counter)
      await page.getByRole('textbox', { name: copy.counter.firstWord }).fill('tren')
      await page.getByRole('textbox', { name: copy.counter.secondWord }).fill('veloz')
      await page.getByRole('button', { name: copy.counter.verify }).click()

      await expect(
        page.getByRole('heading', { level: 1, name: copy.errors.device_locked.title }),
      ).toBeVisible()
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
      await page.getByRole('button', { name: copy.result.back }).click()
      await expect(page.getByRole('button', { name: copy.counter.verify })).toBeVisible()
    })

    test('unpairs this phone after confirming', async ({ page, makeAxeBuilder }) => {
      const calls = await mockCounterApi(page)
      await page.goto(paths.counter)

      await page.getByRole('button', { name: copy.counter.unpair }).click()
      const dialog = page.getByRole('dialog', { name: copy.counter.unpairDialog.title })
      await expect(dialog).toBeVisible()
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
      await dialog.getByRole('button', { name: copy.counter.unpairDialog.confirm }).click()

      await expect(page).toHaveURL(paths.counterPairing)
      expect(calls.unpaired).toBe(1)
    })
  })
})
