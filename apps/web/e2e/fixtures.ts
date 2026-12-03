import { AxeBuilder } from '@axe-core/playwright'
import { test as base, expect, type Page } from '@playwright/test'

import { mockConfig } from './mocks'
import { settleEntryAnimations } from './pageChecks'

// Scans the settled page: content that is still rising or popping in is half-transparent, and
// axe would measure its contrast mid-animation.
class SettledAxeBuilder extends AxeBuilder {
  readonly #page: Page

  constructor(page: Page) {
    super({ page })
    this.#page = page
  }

  override async analyze() {
    await settleEntryAnimations(this.#page)
    return super.analyze()
  }
}

interface Fixtures {
  makeAxeBuilder: () => AxeBuilder
  failOnPageErrors: void
  // Every test starts without sign-in configured; mockConfig() in a test overrides it.
  defaultRuntimeConfig: void
  failOnUnmockedApi: void
}

interface Options {
  // Console errors a test expects, for example the browser's log line for a mocked failed
  // API response. Everything else (uncaught errors, CSP violations) still fails the test.
  allowedConsoleErrors: RegExp[]
}

export const test = base.extend<Fixtures & Options>({
  allowedConsoleErrors: [[], { option: true }],
  // Any uncaught exception or console error (including a CSP violation) fails the test.
  failOnPageErrors: [
    async ({ page, allowedConsoleErrors }, provide) => {
      const errors: string[] = []
      page.on('pageerror', (error) => errors.push(error.message))
      page.on('console', (message) => {
        const text = message.text()
        if (message.type() !== 'error') return
        if (allowedConsoleErrors.some((pattern) => pattern.test(text))) return
        errors.push(text)
      })
      await provide()
      expect(errors).toEqual([])
    },
    { auto: true },
  ],
  // MSW doesn't run in e2e, and the preview server proxies /api to a local API that may or may
  // not be running: a request without a page.route() mock would pass or fail by timing. This
  // route is registered first, so every mock a test adds wins over it; what still reaches it is
  // answered 404 and fails the test, naming the request.
  failOnUnmockedApi: [
    async ({ page }, provide) => {
      const unmocked: string[] = []
      await page.route(
        (url) => url.pathname.startsWith('/api/'),
        (route) => {
          const request = route.request()
          unmocked.push(`${request.method()} ${new URL(request.url()).pathname}`)
          return route.fulfill({
            status: 404,
            json: { errors: [{ code: 'not_found', description: 'No mock for this request' }] },
          })
        },
      )
      await provide()
      expect(unmocked, 'API requests without a page.route() mock').toEqual([])
    },
    { auto: true },
  ],
  // public/config.json is the local developer's (the local identity provider); tests don't use it.
  defaultRuntimeConfig: [
    async ({ page }, provide) => {
      await mockConfig(page)
      await provide()
    },
    { auto: true },
  ],
  makeAxeBuilder: async ({ page }, provide) => {
    await provide(() =>
      new SettledAxeBuilder(page).withTags([
        'wcag2a',
        'wcag2aa',
        'wcag21a',
        'wcag21aa',
        'wcag22aa',
      ]),
    )
  },
})

export { expect }
