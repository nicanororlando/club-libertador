import type { Page } from '@playwright/test'

import { accountCopy } from '@/data/es-AR/account'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { landing } from '@/data/es-AR/landing'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { paths } from '@/data/paths'
import { UI_PREFERENCES_KEY } from '@/features/preferences/uiPreferences'
import { mockPreferences, mockPromotions, mockSubscriber } from '@/mocks/data'
import { tokens } from '@/styles/tokens'

import { expect, test } from './fixtures'
import {
  fakePushService,
  fakePushSubscription,
  mockAuth0,
  mockDiscoveryApi,
  mockPlans,
  mockPreferencesApi,
} from './mocks'

const copy = accountCopy.preferences
const pushCopy = copy.notifications

function rgb(hex: string): string {
  const [red, green, blue] = [1, 3, 5].map((index) =>
    Number.parseInt(hex.slice(index, index + 2), 16),
  )
  return `rgb(${red}, ${green}, ${blue})`
}

async function openAccount(page: Page) {
  await page.goto(paths.account)
  await expect(page.getByRole('heading', { level: 2, name: copy.title })).toBeVisible()
  await expect(page.getByRole('group', { name: copy.theme.legend })).toBeVisible()
}

test.describe('preferences', () => {
  test('applies the dark theme and large text at once and on the next visit', async ({
    page,
    makeAxeBuilder,
  }) => {
    await mockAuth0(page)
    const calls = await mockPreferencesApi(page)
    await openAccount(page)

    await page.getByRole('radio', { name: copy.theme.options.DARK }).check()
    await page.getByRole('radio', { name: copy.textSize.options.LARGE }).check()

    const html = page.locator('html')
    await expect(html).toHaveAttribute('data-theme', 'dark')
    await expect(html).toHaveAttribute('data-text-size', 'large')
    await expect(page.locator('body')).toHaveCSS('background-color', rgb(tokens.darkColors.surface))
    await expect(page.getByText(copy.saved)).toBeVisible()
    expect(calls.saves.at(-1)).toEqual({ ...mockPreferences, theme: 'DARK', textSize: 'LARGE' })
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    // The next visit paints them before the app starts (next test).
    expect(await page.evaluate((key) => localStorage.getItem(key), UI_PREFERENCES_KEY)).toBe(
      JSON.stringify({ theme: 'DARK', textSize: 'LARGE' }),
    )
  })

  test('paints the saved theme before the app starts', async ({ page }) => {
    await mockPlans(page)
    await page.addInitScript(
      (key) => localStorage.setItem(key, JSON.stringify({ theme: 'DARK', textSize: 'LARGE' })),
      UI_PREFERENCES_KEY,
    )
    // Holds the runtime settings, so the app can't start while the first paint is checked.
    const gate: { release?: () => void } = {}
    const held = new Promise<void>((resolve) => {
      gate.release = resolve
    })
    await page.route('**/config.json', async (route) => {
      await held
      await route.fallback()
    })

    await page.goto(paths.home, { waitUntil: 'domcontentloaded' })

    await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark')
    await expect(page.locator('html')).toHaveAttribute('data-text-size', 'large')
    await expect(page.locator('body')).toHaveCSS('background-color', rgb(tokens.darkColors.surface))
    gate.release?.()
    await expect(page.getByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()
  })

  test('shows the favorite categories first in the feed', async ({ page }) => {
    await mockDiscoveryApi(page)
    await mockAuth0(page, mockSubscriber)
    const calls = await mockPreferencesApi(page)
    await openAccount(page)

    await page.getByRole('button', { name: 'Salud' }).click()
    await page.getByRole('button', { name: 'Restaurantes' }).click()
    await expect.poll(() => calls.saves.at(-1)?.favoriteCategoryIds).toEqual(['cat_04', 'cat_02'])

    // In-app navigation: a reload would sign in again (tokens live in memory).
    await page.getByRole('banner').getByRole('link', { name: uiLabels.homeLink }).click()
    const chips = page
      .getByRole('group', { name: discoveryCopy.feed.categories })
      .getByRole('button')
    await expect(chips).toHaveText([
      discoveryCopy.feed.allCategories,
      'Salud',
      'Restaurantes',
      'Supermercados',
      'Indumentaria',
    ])
  })
})

test.describe('new promotion notifications', () => {
  test('subscribes this browser when turned on and removes it when turned off', async ({
    page,
    makeAxeBuilder,
  }) => {
    await fakePushService(page)
    await mockAuth0(page)
    const calls = await mockPreferencesApi(page, { favoriteCategoryIds: ['cat_01'] })
    await openAccount(page)
    const toggle = page.getByRole('checkbox', { name: pushCopy.label })
    // The first visit installs the service worker (the precache) before push can be checked.
    await expect(toggle).toBeEnabled({ timeout: 20_000 })

    // Controlled: it turns on once the browser and the API agree, so click rather than check().
    await toggle.click()

    // Subscribing waits for the service worker to finish installing.
    await expect(toggle).toBeChecked({ timeout: 20_000 })
    expect(calls.subscriptions).toEqual([fakePushSubscription])
    expect(calls.saves.at(-1)?.notifyNewPromotions).toBe(true)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await toggle.click()

    await expect(toggle).not.toBeChecked()
    expect(calls.unsubscriptions).toEqual([{ endpoint: fakePushSubscription.endpoint }])
    expect(calls.saves.at(-1)?.notifyNewPromotions).toBe(false)
  })

  test.describe('without push configured', () => {
    test.use({ allowedConsoleErrors: [/status of 503/] })

    test('says when push is not available yet', async ({ page, makeAxeBuilder }) => {
      await fakePushService(page)
      await mockAuth0(page)
      await mockPreferencesApi(page, {}, { pushAvailable: false })
      await openAccount(page)

      await expect(page.getByText(pushCopy.states.unavailable)).toBeVisible({ timeout: 20_000 })
      await expect(page.getByRole('checkbox', { name: pushCopy.label })).toBeDisabled()
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    })
  })
})

test.describe('dark system theme', () => {
  test.use({ colorScheme: 'dark' })

  test('follows the system on the landing', async ({ page, makeAxeBuilder }) => {
    await mockPlans(page)
    await page.goto(paths.home)
    await expect(page.getByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()

    await expect(page.locator('html')).not.toHaveAttribute('data-theme')
    await expect(page.locator('body')).toHaveCSS('background-color', rgb(tokens.darkColors.surface))
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('keeps the member pages readable', async ({ page, makeAxeBuilder }) => {
    await mockDiscoveryApi(page)
    await mockAuth0(page, mockSubscriber)
    await openAccount(page)
    await expect(page.getByRole('button', { name: 'Salud' })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('banner').getByRole('link', { name: uiLabels.homeLink }).click()
    await expect(page.getByRole('article')).toHaveCount(mockPromotions.length)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('the member can still pick the light theme', async ({ page }) => {
    await mockAuth0(page)
    await mockPreferencesApi(page, { theme: 'LIGHT' })
    await openAccount(page)

    await expect(page.locator('html')).toHaveAttribute('data-theme', 'light')
    await expect(page.locator('body')).toHaveCSS('background-color', rgb(tokens.colors.surface))
  })
})
