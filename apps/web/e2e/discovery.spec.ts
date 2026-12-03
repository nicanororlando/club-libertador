import type { Page } from '@playwright/test'

import { discoveryCopy } from '@/data/es-AR/discovery'
import { sessionCopy } from '@/data/es-AR/session'
import { FEED_PARAMS, paths, promotionPath } from '@/data/paths'
import { mockPromotionDetail, mockPromotions, mockSubscriber } from '@/mocks/data'

import { expect, test } from './fixtures'
import { mockAuth0, mockDiscoveryApi } from './mocks'

const copy = discoveryCopy

// Core Web Vitals budget for the member home on the mobile and desktop profiles
// (.github/playbooks/testing.md): LCP < 2.5 s and CLS < 0.1, here with the API mocked.
const LCP_BUDGET_MS = 2500
const CLS_BUDGET = 0.1

// The home is public: a visitor sees the landing until signing in from the header.
async function signInAtHome(page: Page, path: string = paths.home) {
  await mockDiscoveryApi(page)
  await mockAuth0(page, mockSubscriber)
  await page.goto(path)
  await page.getByRole('banner').getByRole('button', { name: sessionCopy.signIn }).click()
  await expect(page.getByRole('heading', { level: 2, name: copy.feed.title })).toBeVisible()
}

test.describe('promotion discovery', () => {
  test('filters the feed by category, searches and opens a promotion', async ({
    page,
    makeAxeBuilder,
  }) => {
    await signInAtHome(page)
    const cards = page.getByRole('article')
    await expect(cards).toHaveCount(mockPromotions.length)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('button', { name: 'Indumentaria' }).click()
    await expect(page).toHaveURL(`${paths.home}?${FEED_PARAMS.category}=cat_03`)
    await expect(cards).toHaveCount(1)
    await page.getByRole('button', { name: copy.feed.allCategories }).click()
    await expect(cards).toHaveCount(mockPromotions.length)

    await page.getByRole('searchbox', { name: copy.feed.searchLabel }).fill('cafe')
    await expect(page).toHaveURL(`${paths.home}?${FEED_PARAMS.query}=cafe`)
    await expect(cards).toHaveCount(1)
    const promotion = mockPromotions[2]!
    await page.getByRole('link', { name: promotion.title }).click()

    await expect(page).toHaveURL(promotionPath(promotion.id))
    await expect(page.getByRole('heading', { level: 1, name: promotion.title })).toBeVisible()
    const detail = mockPromotionDetail(promotion)
    await expect(
      page.getByRole('link', { name: copy.detail.call(detail.businessPhone) }),
    ).toHaveAttribute('href', /^tel:\+/)
    await expect(page.getByRole('heading', { name: copy.detail.redeemTitle })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.goBack()
    await expect(page.getByRole('searchbox', { name: copy.feed.searchLabel })).toHaveValue('cafe')
    await expect(cards).toHaveCount(1)
  })

  test('says when a search finds nothing', async ({ page, makeAxeBuilder }) => {
    await signInAtHome(page, `${paths.home}?${FEED_PARAMS.query}=zapatos`)

    await expect(page.getByText(copy.feed.noResults('zapatos'))).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test.describe('unavailable promotion', () => {
    test.use({ allowedConsoleErrors: [/status of 404/] })

    test('explains that the promotion is no longer available', async ({ page }) => {
      await mockDiscoveryApi(page)
      await mockAuth0(page, mockSubscriber)
      await page.goto(promotionPath('pro_vencida'))

      await expect(
        page.getByRole('heading', { level: 1, name: copy.detail.notFound }),
      ).toBeVisible()
    })
  })

  test('keeps the member home within the web vitals budget', async ({ page }) => {
    // Measured on the document the sign-in returns to, which renders the feed.
    await signInAtHome(page)
    await expect(page.getByRole('article')).toHaveCount(mockPromotions.length)

    const { lcp, cls } = await page.evaluate(
      () =>
        new Promise<{ lcp: number; cls: number }>((resolve) => {
          let largest = 0
          let shifts = 0
          new PerformanceObserver((list) => {
            for (const entry of list.getEntries()) largest = Math.max(largest, entry.startTime)
          }).observe({ type: 'largest-contentful-paint', buffered: true })
          new PerformanceObserver((list) => {
            for (const entry of list.getEntries() as (PerformanceEntry & {
              value: number
              hadRecentInput: boolean
            })[]) {
              if (!entry.hadRecentInput) shifts += entry.value
            }
          }).observe({ type: 'layout-shift', buffered: true })
          requestAnimationFrame(() =>
            requestAnimationFrame(() => resolve({ lcp: largest, cls: shifts })),
          )
        }),
    )

    expect(lcp).toBeGreaterThan(0)
    expect(lcp).toBeLessThan(LCP_BUDGET_MS)
    expect(cls).toBeLessThan(CLS_BUDGET)
  })
})
