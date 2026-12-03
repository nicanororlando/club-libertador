import type { Page } from '@playwright/test'

import { credentialCopy } from '@/data/es-AR/credential'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { sessionCopy } from '@/data/es-AR/session'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { paths, promotionPath } from '@/data/paths'
import { mockMe, mockPromotions, mockSubscriber } from '@/mocks/data'
import type { MeResponse } from '@/services/api-types'

import { expect, test } from './fixtures'
import { mockAuth0, mockDiscoveryApi } from './mocks'
import { CLS_BUDGET, cumulativeLayoutShift, fitsViewportWidth } from './pageChecks'

const tour = welcomeCopy.tour
const card = welcomeCopy.memberCard

async function signInAtHome(page: Page, me: MeResponse) {
  await mockAuth0(page, me)
  await page.goto(paths.home)
  await page.getByRole('banner').getByRole('button', { name: sessionCopy.signIn }).click()
}

const stepTitles = [tour.plan, tour.discover, tour.credential, tour.confirmation].map(
  (step) => step.title,
)

// A step's marker ("Paso 2 Descubrí promociones"); the current one has aria-current="step".
function marker(page: Page, position: number) {
  return page.getByRole('button', {
    name: `${tour.markerPrefix} ${position} ${stepTitles[position - 1]}`,
  })
}

test.describe('member welcome', () => {
  test('welcomes a member without a membership and walks through how the club works', async ({
    page,
    makeAxeBuilder,
  }) => {
    await signInAtHome(page, mockMe)

    await expect(
      page.getByRole('heading', {
        level: 1,
        name: `${welcomeCopy.hello(mockMe.displayName)} ${welcomeCopy.title}`,
      }),
    ).toBeVisible()
    await expect(
      page.getByRole('main').getByRole('link', { name: welcomeCopy.startTrial }),
    ).toHaveAttribute('href', paths.plans)
    const region = page.getByRole('region', { name: tour.title })
    await expect(region.getByRole('group', { name: /de 4$/ })).toHaveCount(4)
    await expect(marker(page, 1)).toHaveAttribute('aria-current', 'step')
    expect(await cumulativeLayoutShift(page)).toBeLessThan(CLS_BUDGET)
    // The slides scroll inside the track, never the page.
    expect(await fitsViewportWidth(page)).toBe(true)

    await page.getByRole('button', { name: tour.pause }).click()
    await expect(page.getByRole('button', { name: tour.play })).toBeVisible()
    // Pausing also stops the looping ring of the example credential (WCAG 2.2.2).
    expect(
      await page.evaluate(
        () =>
          getComputedStyle(document.querySelector('.credential-ring')!, '::before')
            .animationPlayState,
      ),
    ).toBe('paused')
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.getByRole('button', { name: tour.next }).click()
    await expect(marker(page, 2)).toHaveAttribute('aria-current', 'step')
    await expect(region.getByRole('status')).toHaveText(tour.status(2, 4, tour.discover.title))
    await marker(page, 3).click()
    await expect(region.getByRole('status')).toHaveText(tour.status(3, 4, tour.credential.title))

    await page.emulateMedia({ colorScheme: 'dark' })
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('follows a swipe on the steps and stops advancing on its own', async ({ page }) => {
    await signInAtHome(page, { ...mockMe, trialAvailable: false })
    await expect(
      page.getByRole('main').getByRole('link', { name: welcomeCopy.seePlans }),
    ).toBeVisible()
    const track = page.getByRole('group', { name: tour.trackLabel })
    await expect(marker(page, 1)).toHaveAttribute('aria-current', 'step')
    // Each step fits its slide (nothing spills into the next one).
    expect(
      await track.evaluate((element) =>
        Array.from(element.children).every((slide) => slide.scrollWidth <= slide.clientWidth),
      ),
    ).toBe(true)

    await track.evaluate((element) => element.scrollBy({ left: element.clientWidth }))

    await expect(marker(page, 2)).toHaveAttribute('aria-current', 'step')
    await expect(page.getByRole('button', { name: tour.play })).toBeVisible()
    await expect(page.getByRole('region', { name: tour.title }).getByRole('status')).toHaveText(
      tour.status(2, 4, tour.discover.title),
    )
  })

  test('stays on the first step with reduced motion', async ({ page }) => {
    await page.emulateMedia({ reducedMotion: 'reduce' })
    await signInAtHome(page, mockMe)

    await expect(page.getByRole('button', { name: tour.play })).toBeVisible()
    await expect(marker(page, 1)).toHaveAttribute('aria-current', 'step')
  })
})

test.describe('new member welcome card', () => {
  test('shows the tips once and remembers the dismissal', async ({ page, makeAxeBuilder }) => {
    await mockDiscoveryApi(page)
    await signInAtHome(page, mockSubscriber)

    const welcome = page.getByRole('region', { name: card.title })
    await expect(welcome).toBeVisible()
    await expect(welcome.getByRole('link', { name: card.showCredential })).toHaveAttribute(
      'href',
      paths.credential,
    )
    await expect(
      page.getByRole('heading', { level: 2, name: discoveryCopy.feed.title }),
    ).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await welcome.getByRole('button', { name: card.dismiss }).click()

    await expect(welcome).toHaveCount(0)
    await expect(page.getByRole('heading', { name: credentialCopy.shortcut.title })).toBeVisible()
    // Another visit to the home (from a promotion and back) remembers the dismissal.
    await page.getByRole('link', { name: mockPromotions[0]?.title }).click()
    await expect(page).toHaveURL(promotionPath(mockPromotions[0]?.id ?? ''))
    await page.goBack()
    await expect(
      page.getByRole('heading', { level: 2, name: discoveryCopy.feed.title }),
    ).toBeVisible()
    await expect(page.getByRole('link', { name: mockPromotions[0]?.title })).toBeVisible()
    await expect(page.getByRole('region', { name: card.title })).toHaveCount(0)
  })
})
