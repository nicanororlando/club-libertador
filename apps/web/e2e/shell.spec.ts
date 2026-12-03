import { landing } from '@/data/es-AR/landing'
import { primaryNavigation } from '@/data/es-AR/navigation'
import { notFound } from '@/data/es-AR/notFound'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { sectionIds } from '@/data/sectionIds'

import { expect, test } from './fixtures'
import { mockPlans } from './mocks'

test.describe('app shell', () => {
  test.beforeEach(async ({ page }) => {
    await mockPlans(page)
  })

  test('renders the home page in Spanish', async ({ page }) => {
    await page.goto('/')

    await expect(page.getByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()
    await expect(page.locator('html')).toHaveAttribute('lang', 'es-AR')
    await expect(page).toHaveTitle(landing.documentTitle)
  })

  test('moves focus to the main content with the skip link', async ({ page }) => {
    await page.goto('/')
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()

    await page.keyboard.press('Tab')
    const skipLink = page.getByRole('link', { name: uiLabels.skipLink })
    await expect(skipLink).toBeFocused()
    await expect(skipLink).toBeVisible()
    await page.keyboard.press('Enter')

    await expect(page).toHaveURL(new RegExp(`#${sectionIds.mainContent}$`))
    await expect(page.getByRole('main')).toBeFocused()
  })

  test('shows the navigation for the viewport', async ({ page, isMobile }) => {
    await page.goto('/')
    const label = primaryNavigation[0]?.label ?? ''

    const desktopNav = page.getByRole('navigation', { name: uiLabels.primaryNavigation })
    const mobileNav = page.getByRole('navigation', { name: uiLabels.mobileNavigation })
    const visibleNav = isMobile ? mobileNav : desktopNav
    await expect(isMobile ? desktopNav : mobileNav).toBeHidden()
    await expect(visibleNav.getByRole('link', { name: label })).toHaveAttribute(
      'aria-current',
      'page',
    )
  })

  test('shows the not found page for unknown routes and links home', async ({ page }) => {
    await page.goto('/no-existe')

    await expect(page.getByRole('heading', { level: 1, name: notFound.title })).toBeVisible()
    await expect(page).toHaveTitle(notFound.documentTitle)
    await page.getByRole('main').getByRole('link', { name: notFound.action }).click()

    await expect(page).toHaveURL('/')
    await expect(page.getByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()
  })

  for (const path of ['/', '/no-existe']) {
    test(`has no accessibility violations on ${path}`, async ({ page, makeAxeBuilder }) => {
      await page.goto(path)
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible()

      const results = await makeAxeBuilder().analyze()

      expect(results.violations).toEqual([])
    })
  }
})

test.describe('installable app', () => {
  test.beforeEach(async ({ page }) => {
    await mockPlans(page)
  })

  test('serves the manifest and a service worker that never caches the runtime config', async ({
    request,
  }) => {
    const manifest = await (await request.get('/manifest.webmanifest')).json()
    expect(manifest).toMatchObject({ lang: 'es-AR', display: 'standalone', start_url: '/' })

    const serviceWorker = await request.get('/sw.js')
    expect(serviceWorker.ok()).toBe(true)
    const source = await serviceWorker.text()
    expect(source).toContain('index.html')
    expect(source).not.toContain('config.json')
    expect(source).not.toContain('mockServiceWorker')
    // Our own service worker (src/sw.ts): push notifications, and the first-paint theme script
    // precached with the shell.
    expect(source).toMatch(/addEventListener\(.push.,/)
    expect(source).toMatch(/addEventListener\(.notificationclick.,/)
    expect(source).toContain('theme-init.js')
  })

  test('never serves the mock API worker', async ({ request }) => {
    const response = await request.get('/mockServiceWorker.js')

    expect(response.headers()['content-type'] ?? '').not.toMatch(/javascript/)
  })

  test('meets the browser install criteria', async ({ page, browserName, isMobile }) => {
    test.skip(browserName !== 'chromium' || isMobile, 'Checked once, through Chromium DevTools')
    await page.goto('/')
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await page.evaluate(async () => {
      await navigator.serviceWorker.ready
    })

    const session = await page.context().newCDPSession(page)
    const { installabilityErrors } = await session.send('Page.getInstallabilityErrors')

    expect(installabilityErrors).toEqual([])
  })
})
