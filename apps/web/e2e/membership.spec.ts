import { devCheckoutCopy } from '@/data/es-AR/devCheckout'
import { footer } from '@/data/es-AR/footer'
import { membershipCopy } from '@/data/es-AR/membership'
import { plansCopy } from '@/data/es-AR/plans'
import { devCheckoutPath, paths, planChoicePath } from '@/data/paths'
import { formatDate } from '@/lib/format'
import {
  mockBillingSubscription,
  mockDevPreapproval,
  mockMe,
  mockPlans as plans,
  mockSubscriber,
} from '@/mocks/data'

import { expect, test } from './fixtures'
import {
  mercadoPagoCheckoutUrl,
  mockAuth0,
  mockBillingApi,
  mockConfig,
  mockPlans,
  serveMember,
  signInConfig,
} from './mocks'

const copy = membershipCopy

test.describe('subscribe', () => {
  test('sends the member to pay the chosen plan with Mercado Pago', async ({ page }) => {
    const calls = await mockBillingApi(page)
    await mockPlans(page)
    await mockAuth0(page)
    await page.route('https://www.mercadopago.com.ar/**', (route) =>
      route.fulfill({ contentType: 'text/html', body: '<title>Mercado Pago</title><h1>MP</h1>' }),
    )
    await page.goto(paths.plans)
    const business = plans[1]!
    const choose = page.getByRole('button', { name: plansCopy.chooseLabel(business.displayName) })
    // A visitor signs in first and comes back to the plan they chose.
    await choose.click()
    await expect(page).toHaveURL(planChoicePath(business.code))

    await choose.click()

    await expect(page).toHaveURL(mercadoPagoCheckoutUrl)
    expect(calls.checkout).toEqual([{ plan: business.code }])
  })

  test.describe('when Mercado Pago is down', () => {
    test.use({ allowedConsoleErrors: [/status of 503/] })

    test('explains that Mercado Pago is not answering', async ({ page, makeAxeBuilder }) => {
      await mockBillingApi(page, { checkoutStatus: 503 })
      await mockPlans(page)
      await mockAuth0(page)
      await page.goto(paths.plans)
      const choose = page.getByRole('button', {
        name: plansCopy.chooseLabel(plans[0]!.displayName),
      })
      await choose.click()
      await expect(page).toHaveURL(planChoicePath(plans[0]!.code))

      await choose.click()

      await expect(page.getByRole('alert')).toHaveText(copy.errors.payments_unavailable)
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    })
  })

  test('pays in the local checkout and confirms on the membership page', async ({
    page,
    makeAxeBuilder,
  }) => {
    await mockBillingApi(page, { synced: mockBillingSubscription() })
    await mockAuth0(page)
    await mockConfig(page, { ...signInConfig, environment: 'local' })
    const member = await serveMember(page, mockMe)
    const preapprovalUrl = `**/api/dev/mercado-pago/preapprovals/${mockDevPreapproval.id}`
    await page.route(preapprovalUrl, (route) =>
      route.fulfill({ json: { content: mockDevPreapproval, metadata: {} } }),
    )
    await page.route(`${preapprovalUrl}/authorize`, (route) => {
      member.current = mockSubscriber
      return route.fulfill({
        json: { content: { backUrl: mockDevPreapproval.backUrl }, metadata: {} },
      })
    })
    await page.goto(devCheckoutPath(mockDevPreapproval.id))

    await expect(page.getByRole('heading', { level: 1, name: devCheckoutCopy.title })).toBeVisible()
    await expect(page.getByText(devCheckoutCopy.cardValue(mockMe.displayName))).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await page.getByRole('button', { name: devCheckoutCopy.pay }).click()

    await expect(page).toHaveURL(`${paths.membership}?checkout=chk_01`)
    await expect(page.getByText(copy.checkout.confirmed)).toBeVisible()
    await expect(page.getByText(copy.statuses.active)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })
})

test.describe('membership', () => {
  test('shows the subscription and pauses it', async ({ page, makeAxeBuilder }) => {
    const calls = await mockBillingApi(page)
    await mockAuth0(page, mockSubscriber)
    await page.goto(paths.membership)
    await expect(page.getByRole('heading', { level: 1, name: copy.title })).toBeVisible()
    await expect(page.getByText(copy.payments.statuses.APPROVED)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('button', { name: copy.actions.pause }).click()
    const dialog = page.getByRole('dialog', { name: copy.pauseDialog.title })
    await expect(dialog.getByRole('button', { name: copy.pauseDialog.cancel })).toBeFocused()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await dialog.getByLabel(copy.pauseDialog.months).selectOption({
      label: copy.pauseDialog.monthOption(2),
    })
    await dialog.getByRole('button', { name: copy.pauseDialog.submit }).click()

    const pausedUntil = formatDate('2027-02-02T03:00:00.000Z')
    await expect(page.getByText(copy.done.pause(pausedUntil))).toBeVisible()
    await expect(page.getByRole('button', { name: copy.actions.resume })).toBeVisible()
    expect(calls.pause).toEqual([{ months: 2 }])
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('cancels from the "Botón de baja" in the footer', async ({ page, makeAxeBuilder }) => {
    const calls = await mockBillingApi(page)
    await mockPlans(page)
    await mockAuth0(page, mockSubscriber)
    await page.goto(paths.membership)
    await expect(page.getByRole('heading', { level: 1, name: copy.title })).toBeVisible()
    const link = footer.links.find((item) => item.to === paths.membershipCancel)

    await page.getByRole('contentinfo').getByRole('link', { name: link?.label }).click()
    await expect(page.getByRole('heading', { level: 1, name: copy.cancelPage.title })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await page.getByRole('button', { name: copy.cancelPage.action }).click()
    await page
      .getByRole('dialog', { name: copy.cancelDialog.title })
      .getByRole('button', { name: copy.cancelDialog.confirm })
      .click()

    const accessUntil = formatDate('2099-01-15T03:00:00.000Z')
    await expect(page.getByText(copy.done.cancelWithAccess(accessUntil))).toBeVisible()
    expect(calls.cancellations).toBe(1)
  })
})
