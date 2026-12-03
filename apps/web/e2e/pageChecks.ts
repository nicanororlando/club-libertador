import type { Page } from '@playwright/test'

// The Core Web Vitals budget for layout shift (.github/playbooks/testing.md).
export const CLS_BUDGET = 0.1

// One-shot entry animations (content rising or popping in) end in the final state; every axe scan
// waits for them, and for color transitions (fixtures.ts), so contrast is measured on the settled
// page. Looping and scroll-driven ones keep going.
export async function settleEntryAnimations(page: Page) {
  await page.waitForFunction(() =>
    document.getAnimations().every((animation) => {
      // A color transition (for example right after a theme switch) is mid-way between colors.
      if (animation instanceof CSSTransition) return animation.playState === 'finished'
      return (
        !(animation instanceof CSSAnimation) ||
        !/^welcome-(rise|pop)$/.test(animation.animationName) ||
        animation.playState === 'finished'
      )
    }),
  )
}

export async function cumulativeLayoutShift(page: Page): Promise<number> {
  return page.evaluate(
    () =>
      new Promise<number>((resolve) => {
        let shifts = 0
        new PerformanceObserver((list) => {
          for (const entry of list.getEntries() as (PerformanceEntry & {
            value: number
            hadRecentInput: boolean
          })[]) {
            if (!entry.hadRecentInput) shifts += entry.value
          }
        }).observe({ type: 'layout-shift', buffered: true })
        requestAnimationFrame(() => requestAnimationFrame(() => resolve(shifts)))
      }),
  )
}

// Nothing makes the page scroll sideways.
export async function fitsViewportWidth(page: Page): Promise<boolean> {
  return page.evaluate(
    () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
  )
}
