---
applyTo: "apps/web/e2e/**"
---

# Instructions - End-to-End Testing (web, `web-react`)

## 🎯 When to Write an E2E Test

Vitest + React Testing Library is the default for component behavior and visual states. Playwright covers what jsdom cannot: a real browser, real layout, real scrolling, and real color contrast.

- ✅ **DO** add or extend an e2e spec for **every new or changed user flow**: in-page navigation and scrolling, the mobile menu, form submission, anything that depends on viewport size or keyboard focus
- ✅ **DO** add an axe scan for **every new page and every new interactive state** (open menu, open dialog, form error state)
- ❌ **DON'T** re-test component variants, props, or copy in e2e; those belong in unit tests
- Keep the suite small and fast: `npm run test:e2e` is part of the validation gate before every commit

## 📁 Structure

- Specs live in `e2e/*.spec.ts`, one file per flow or area (for example `navigation.spec.ts`, `accessibility.spec.ts`, `contact.spec.ts`)
- **Always import `test` and `expect` from `./fixtures`**, never directly from `@playwright/test`. The shared fixture fails any test whose page throws an uncaught error and provides `makeAxeBuilder()` preconfigured with the WCAG 2.2 A/AA tags
- Every test runs in two projects: `desktop-chromium` and `mobile-chromium` (Pixel 7). For a viewport-specific flow, use the `isMobile` fixture with `test.skip(condition, 'reason')`
- Tests run against the **production bundle** (`vite build` + `vite preview` on port 4173, started by `webServer` in `playwright.config.ts`)
- **Copy and ids come from `src/data`.** Import copy and ids from `@/data/es-AR/*` (the module that owns the page's copy); never hard-code copy or anchor ids in a spec

## 🌐 Network

- MSW runs only in `dev:mock`, so it is **not** active in e2e. Mock API calls per test with `page.route()` (for example `page.route('**/api/contact', ...)`) and cover both the success and the failure response
- Never let an e2e test call a real external service

## 🔍 Locators & Assertions

- ✅ **DO** use role-based locators (`getByRole`, `getByLabel`, `getByText` as a last resort), scoped to a landmark when the same control appears twice (`page.getByRole('banner').getByRole('navigation', ...)`)
- ✅ **DO** use web-first assertions that auto-retry: `toBeVisible`, `toBeHidden`, `toBeInViewport`, `toBeFocused`, `toHaveURL`, `toHaveAttribute`
- ✅ **DO** wait for transitions by asserting their final state (for example `toHaveCSS('transform', 'none')` on the mobile drawer) before an axe scan
- ✅ **DO** `await` every Playwright call; no floating promises (`core.instructions.md`)
- ❌ **NEVER** use `page.waitForTimeout()` or fixed sleeps
- ❌ **NEVER** select by CSS class, Tailwind utility, or XPath; the only id selectors allowed are section anchors defined in `src/data`

## ♿ Accessibility

- Scan with `const results = await makeAxeBuilder().analyze()` and assert `expect(results.violations).toEqual([])`
- `analyze()` first waits for the one-shot entry animations (`enter-rise`, `enter-pop` and the welcome walkthrough's) to finish, so contrast is never measured on half-transparent content; other transitions still need the final-state assertion above
- This is where **color contrast** is enforced, because jsdom cannot evaluate it
- axe marks contrast as *incomplete* (not failed) for text over gradients or images. Check those pairs by hand against the required contrast pairs in `.agent-os/product/design-system.md`
- ❌ **NEVER** use `disableRules()`, `exclude()`, or narrower tags to make a scan pass. Fix the UI, or record the problem and ask

## ▶️ Running

```bash
npm run test:e2e                                                  # Full suite (validation gate)
npm run test:e2e:ui                                               # Interactive Playwright UI
npm run test:e2e:report                                           # Open the last HTML report
npx playwright test e2e/navigation.spec.ts --project=mobile-chromium   # One file, one project
```

- First-time setup: `npx playwright install chromium`
- Locally, an already running server on port 4173 is reused. Stop stale `vite preview` processes if results look outdated
- Failure artifacts go to `playwright-report/` and `test-results/` (git-ignored). Traces are recorded on the first retry; CI uploads the HTML report as an artifact
