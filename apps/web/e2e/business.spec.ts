import { businessCopy, businessDays } from '@/data/es-AR/business'
import { primaryNavigation } from '@/data/es-AR/navigation'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { paths } from '@/data/paths'
import { mockBusiness, mockSubscriber, mockSubscription } from '@/mocks/data'
import { BUSINESS_DAYS, type MeResponse } from '@/services/api-types'

import { expect, test } from './fixtures'
import { mockAuth0, mockBusinessApi } from './mocks'

const form = businessCopy.form

// A member with an active BUSINESS subscription (synthetic data).
const owner: MeResponse = {
  ...mockSubscriber,
  plan: 'BUSINESS',
  subscription: { ...mockSubscription, plan: 'BUSINESS' },
}

test.describe('business profile', () => {
  // GET /businesses/me answers 404 until the owner registers a business.
  test.use({ allowedConsoleErrors: [/status of 404/] })

  test('registers the business from "Mi comercio"', async ({ page, makeAxeBuilder, isMobile }) => {
    const calls = await mockBusinessApi(page)
    await mockAuth0(page, owner)
    await page.goto(paths.business)
    const navigation = page.getByRole('navigation', {
      name: isMobile ? uiLabels.mobileNavigation : uiLabels.primaryNavigation,
    })
    const myBusiness = primaryNavigation.find((item) => item.to === paths.business)
    await expect(navigation.getByRole('link', { name: myBusiness?.label })).toHaveAttribute(
      'aria-current',
      'page',
    )

    await page.getByRole('link', { name: businessCopy.registerCta.action }).click()
    await expect(
      page.getByRole('heading', { level: 1, name: businessCopy.registerPage.title }),
    ).toBeVisible()
    await page.getByRole('button', { name: businessCopy.registerPage.submit }).click()
    await expect(page.getByLabel(form.name)).toBeFocused()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByLabel(form.name).fill(mockBusiness.name)
    await page.getByLabel(form.category).selectOption({ label: mockBusiness.categoryName })
    await page.getByLabel(form.address).fill(mockBusiness.address)
    await page.getByLabel(form.phone).fill(mockBusiness.phone)
    await page.getByLabel(businessDays.MONDAY, { exact: true }).fill('8 a 13')
    for (const day of BUSINESS_DAYS.slice(1)) {
      await page.getByRole('checkbox', { name: form.closedOn(businessDays[day]) }).check()
    }
    await page.getByRole('button', { name: businessCopy.registerPage.submit }).click()

    await expect(page).toHaveURL(paths.business)
    await expect(page.getByText(businessCopy.registerPage.done)).toBeVisible()
    await expect(page.getByRole('heading', { name: mockBusiness.name })).toBeVisible()
    expect(calls.writes).toEqual([
      {
        method: 'POST',
        body: {
          name: mockBusiness.name,
          categoryId: mockBusiness.categoryId,
          address: mockBusiness.address,
          phone: mockBusiness.phone,
          hours: { MONDAY: '8 a 13' },
        },
      },
    ])
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('edits the business profile', async ({ page, makeAxeBuilder }) => {
    const calls = await mockBusinessApi(page, mockBusiness)
    await mockAuth0(page, owner)
    await page.goto(paths.businessProfile)
    await expect(page.getByLabel(form.name)).toHaveValue(mockBusiness.name)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByLabel(form.phone).fill('+54 343 400-9999')
    await page.getByRole('button', { name: businessCopy.profilePage.submit }).click()

    await expect(page.getByText(businessCopy.profilePage.done)).toBeVisible()
    expect(calls.writes.map((write) => write.body.phone)).toEqual(['+54 343 400-9999'])
  })

  test('explains why the business is hidden after the plan lapsed', async ({
    page,
    makeAxeBuilder,
  }) => {
    await mockBusinessApi(page, { ...mockBusiness, visible: false })
    await mockAuth0(page, { ...owner, entitled: false, subscription: null })
    await page.goto(paths.business)

    await expect(page.getByText(businessCopy.summary.planLapsed)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })
})
