import { exampleCredentialWords, landing } from '@/data/es-AR/landing'
import { notFound } from '@/data/es-AR/notFound'
import { plansCopy } from '@/data/es-AR/plans'
import { sessionCopy } from '@/data/es-AR/session'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { paths } from '@/data/paths'
import { sectionIds } from '@/data/sectionIds'

import { expect, test } from './fixtures'
import { auth0Domain, mockConfig, mockPlans, signInConfig } from './mocks'
import { CLS_BUDGET, cumulativeLayoutShift, fitsViewportWidth } from './pageChecks'

test.describe('landing and plans', () => {
  test('goes from the landing to the plans and signs in to choose one', async ({
    page,
    makeAxeBuilder,
  }) => {
    await mockConfig(page, signInConfig)
    await mockPlans(page)
    await page.route(`https://${auth0Domain}/authorize?**`, (route) =>
      route.fulfill({ contentType: 'text/html', body: '<title>Auth0</title><h1>Auth0</h1>' }),
    )
    await page.goto('/')
    await expect(page.getByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()

    await page.getByRole('link', { name: landing.hero.action }).first().click()

    await expect(page).toHaveURL(paths.plans)
    await expect(page.getByRole('heading', { level: 2, name: 'Negocios' })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await page.getByRole('button', { name: plansCopy.chooseLabel('Negocios') }).click()

    await expect(page).toHaveURL(new RegExp(`^https://${auth0Domain}/authorize`))
  })

  test('has no accessibility violations on the landing', async ({ page, makeAxeBuilder }) => {
    await mockPlans(page)
    await page.goto('/')
    await expect(
      page.getByRole('heading', { level: 3, name: 'Premium', exact: true }),
    ).toBeVisible()

    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test.describe('when the plans fail to load', () => {
    test.use({ allowedConsoleErrors: [/status of 500/] })

    test('shows an error and retries', async ({ page, makeAxeBuilder }) => {
      await mockPlans(page, 500)
      await page.goto(paths.plans)

      await expect(page.getByRole('alert')).toContainText(plansCopy.error)
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
      await page.unrouteAll()
      await mockPlans(page)
      await page.getByRole('button', { name: plansCopy.retry }).click()

      await expect(page.getByRole('heading', { level: 2, name: 'Cliente' })).toBeVisible()
    })
  })
})

test.describe('landing examples', () => {
  const { demo, categories, faq } = landing
  const [firstWords, secondWords] = exampleCredentialWords

  test.beforeEach(async ({ page }) => {
    await mockPlans(page)
    await page.goto('/')
    await expect(page.getByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()
  })

  test('loads without layout shift or sideways scroll and links to the demo', async ({ page }) => {
    await expect(
      page.getByRole('heading', { level: 3, name: 'Premium', exact: true }),
    ).toBeVisible()

    expect(await cumulativeLayoutShift(page)).toBeLessThan(CLS_BUDGET)
    expect(await fitsViewportWidth(page)).toBe(true)

    await page.getByRole('link', { name: landing.hero.demoAction }).click()

    await expect(page).toHaveURL(new RegExp(`#${sectionIds.demo}$`))
    await expect(page.getByRole('heading', { level: 2, name: demo.title })).toBeInViewport()
  })

  test('walks through how the club works, step by step', async ({ page, makeAxeBuilder }) => {
    const tour = welcomeCopy.tour
    const titles = [tour.plan, tour.discover, tour.credential, tour.confirmation].map(
      (step) => step.title,
    )
    const region = page.getByRole('region', { name: tour.title })
    const marker = (position: number) =>
      region.getByRole('button', {
        name: `${tour.markerPrefix} ${position} ${titles[position - 1]}`,
      })
    await region.scrollIntoViewIfNeeded()

    await expect(region.getByRole('group', { name: /de 4$/ })).toHaveCount(4)
    await expect(marker(1)).toHaveAttribute('aria-current', 'step')
    await expect(region.getByRole('button', { name: tour.pause })).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await region.getByRole('button', { name: tour.next }).click()

    await expect(marker(2)).toHaveAttribute('aria-current', 'step')
    await expect(region.getByRole('status')).toHaveText(tour.status(2, 4, tour.discover.title))
    await expect(region.getByRole('button', { name: tour.play })).toBeVisible()
    await marker(4).click()
    await expect(region.getByRole('status')).toHaveText(tour.status(4, 4, tour.confirmation.title))
    expect(await fitsViewportWidth(page)).toBe(true)

    await page.emulateMedia({ colorScheme: 'dark' })
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('simulates a redemption by scanning and by typing the two words', async ({
    page,
    makeAxeBuilder,
  }) => {
    const member = page.getByRole('figure', { name: demo.memberPhone })
    const counter = page.getByRole('figure', { name: demo.counterPhone })
    await expect(member.getByText(firstWords)).toBeVisible()

    await counter.getByRole('button', { name: demo.counter.scan }).click()

    await expect(counter.getByText(demo.counter.successTitle)).toBeVisible()
    await expect(counter.getByRole('button', { name: demo.counter.again })).toBeFocused()
    await expect(member.getByText(demo.member.used)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await counter.getByRole('button', { name: demo.counter.again }).click()

    await expect(member.getByText(secondWords)).toBeVisible()
    await expect(counter.getByRole('button', { name: demo.counter.scan })).toBeFocused()
    const words = counter.getByRole('textbox', { name: demo.counter.wordsLabel })
    await words.fill('otras palabras')
    await words.press('Enter')

    await expect(counter.getByText(demo.counter.wordsWrong)).toBeVisible()
    await expect(words).toBeFocused()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await words.fill(secondWords.toUpperCase())
    await words.press('Enter')

    await expect(counter.getByText(demo.counter.successTitle)).toBeVisible()
    expect(await fitsViewportWidth(page)).toBe(true)
  })

  test('shows an example promotion of the chosen category and answers a question', async ({
    page,
    makeAxeBuilder,
  }) => {
    const [first, second] = categories.examples
    const group = page.getByRole('group', { name: categories.legend })
    await expect(page.getByRole('heading', { level: 3, name: first.benefit })).toBeVisible()

    await group.getByRole('button', { name: second.category }).click()

    await expect(group.getByRole('button', { name: second.category })).toHaveAttribute(
      'aria-pressed',
      'true',
    )
    await expect(page.getByRole('heading', { level: 3, name: second.benefit })).toBeVisible()
    await expect(page.getByRole('heading', { level: 3, name: first.benefit })).toBeHidden()
    const question = faq.items[2]
    await expect(page.getByText(question.answer)).toBeHidden()

    await page.getByText(question.question).click()

    await expect(page.getByText(question.answer)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.emulateMedia({ colorScheme: 'dark' })
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })
})
test.describe('pre-launch mode', () => {
  test.beforeEach(async ({ page }) => {
    await mockConfig(page, { launchMode: 'PRELAUNCH' })
  })

  test('shows the landing with static plans and never calls the API', async ({
    page,
    makeAxeBuilder,
  }) => {
    const apiCalls: string[] = []
    page.on('request', (request) => {
      if (new URL(request.url()).pathname.startsWith('/api')) apiCalls.push(request.url())
    })
    await page.goto('/')

    await expect(page.getByText(landing.hero.prelaunchLead)).toBeVisible()
    await expect(page.getByRole('banner').getByText(sessionCopy.comingSoon)).toBeVisible()
    await expect(
      page.getByRole('heading', { level: 3, name: 'Premium', exact: true }),
    ).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    expect(apiCalls).toEqual([])
  })

  test('answers the plans page with 404', async ({ page }) => {
    await page.goto(paths.plans)

    await expect(page.getByRole('heading', { level: 1, name: notFound.title })).toBeVisible()
  })
})
