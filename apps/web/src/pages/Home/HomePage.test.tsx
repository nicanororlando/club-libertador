import { screen, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { discoveryCopy } from '@/data/es-AR/discovery'
import { landing } from '@/data/es-AR/landing'
import { plansCopy } from '@/data/es-AR/plans'
import { sessionCopy } from '@/data/es-AR/session'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { paths } from '@/data/paths'
import { sectionIds } from '@/data/sectionIds'
import { formatList } from '@/lib/format'
import { mockCategories } from '@/mocks/data'
import { server } from '@/mocks/server'
import { auth0Mock } from '@/test/auth0Mock'
import { prelaunchConfig, recordRequests, renderApp, signInAs } from '@/test/renderApp'

import HomePage from './HomePage'

function section(id: string) {
  return within(document.getElementById(id)!.closest('section')!)
}

describe('HomePage for visitors', () => {
  it('renders the landing sections with the plans from the API', async () => {
    const { container } = renderApp('/')

    expect(await screen.findByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()
    for (const link of screen.getAllByRole('link', { name: landing.hero.action })) {
      expect(link).toHaveAttribute('href', paths.plans)
    }
    // "Cómo funciona" is the walkthrough with example data, linked as #como-funciona.
    const tour = screen.getByRole('region', { name: welcomeCopy.tour.title })
    expect(within(tour).getByRole('heading', { level: 2 })).toHaveAttribute(
      'id',
      sectionIds.howItWorks,
    )
    expect(within(tour).getAllByRole('group', { name: /de 4$/ })).toHaveLength(4)
    expect(within(tour).getByText(welcomeCopy.tour.plan.description(true))).toBeInTheDocument()
    expect(within(tour).getByText(welcomeCopy.tour.plan.freeMonth)).toBeInTheDocument()
    expect(
      within(tour).getByText(
        welcomeCopy.tour.discover.illustration(formatList(landing.categories.items.slice(0, 3))),
      ),
    ).toBeInTheDocument()
    expect(within(tour).getAllByText(landing.demo.counter.member).length).toBeGreaterThan(0)
    expect(within(tour).getByRole('button', { name: welcomeCopy.tour.next })).toBeEnabled()
    expect(screen.getByRole('link', { name: landing.hero.demoAction })).toHaveAttribute(
      'href',
      `#${sectionIds.demo}`,
    )
    expect(screen.getByRole('heading', { level: 2, name: landing.demo.title })).toBeVisible()
    expect(section(sectionIds.categories).getAllByRole('button')).toHaveLength(10)
    expect(await section(sectionIds.plansTeaser).findByText('Negocios')).toBeVisible()
    expect(
      section(sectionIds.plansTeaser).getByText(landing.plansTeaser.audiences.BUSINESS),
    ).toBeVisible()
    expect(screen.getByRole('heading', { name: landing.businesses.title })).toBeVisible()
    expect(screen.getByRole('heading', { level: 2, name: landing.faq.title })).toBeVisible()
    expect(
      section(sectionIds.closing).getByRole('link', { name: landing.closing.action }),
    ).toHaveAttribute('href', paths.plans)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows an error in the plans teaser when the plans fail to load', async () => {
    server.use(http.get('/api/v1/plans', () => new HttpResponse(null, { status: 404 })))

    renderApp('/')

    expect(await screen.findByRole('alert')).toHaveTextContent(plansCopy.error)
  })
})

describe('HomePage in pre-launch mode', () => {
  it('uses static copy, says "Muy pronto" and never calls /api', async () => {
    const requests = recordRequests()
    const { container } = renderApp('/', { config: prelaunchConfig })

    expect(await screen.findByText(landing.hero.prelaunchLead)).toBeVisible()
    expect(screen.getByRole('link', { name: landing.hero.contact })).toHaveAttribute(
      'href',
      landing.contactHref,
    )
    expect(screen.getByRole('region', { name: welcomeCopy.tour.title })).toBeVisible()
    expect(section(sectionIds.plansTeaser).getByText('Premium')).toBeVisible()
    expect(section(sectionIds.closing).getByText(landing.closing.prelaunchLead)).toBeVisible()
    expect(
      section(sectionIds.closing).getByRole('link', { name: landing.closing.contact }),
    ).toHaveAttribute('href', landing.contactHref)
    expect(screen.queryByRole('link', { name: landing.hero.action })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: sessionCopy.signIn })).not.toBeInTheDocument()
    expect(requests.filter((path) => path.startsWith('/api'))).toEqual([])
    expect(await axe(container)).toHaveNoViolations()
  })
})

describe('HomePage while the session loads', () => {
  it('shows the loading state, not the landing, and asks for no plans', async () => {
    auth0Mock.state = { isLoading: true, isAuthenticated: false, error: undefined }
    const requests = recordRequests()
    // Rendered eagerly, so the loading state can't be the lazy chunk's Suspense fallback.
    const { container } = renderApp('/', { pages: [{ path: '/', element: <HomePage /> }] })

    expect(screen.getByText(uiLabels.loading)).toBeVisible()
    expect(screen.queryByRole('heading', { level: 1 })).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
    expect(requests).not.toContain('/api/v1/plans')
  })
})

describe('HomePage for members', () => {
  const welcome = welcomeCopy

  function welcomeHeading(name: string) {
    return screen.findByRole('heading', {
      level: 1,
      name: `${welcome.hello(name)} ${welcome.title}`,
    })
  }

  it('welcomes a member without a membership by name, with how the club works', async () => {
    const me = signInAs()
    const { container } = renderApp('/')

    expect(await welcomeHeading(me.displayName)).toBeVisible()
    expect(screen.getByText(welcome.lead)).toBeVisible()
    expect(screen.getByRole('link', { name: welcome.startTrial })).toHaveAttribute(
      'href',
      paths.plans,
    )
    const tour = screen.getByRole('region', { name: welcome.tour.title })
    expect(within(tour).getAllByRole('group', { name: /de 4$/ })).toHaveLength(4)
    expect(within(tour).getByText(welcome.tour.plan.description(true))).toBeInTheDocument()
    expect(within(tour).getByText(welcome.tour.plan.freeMonth)).toBeInTheDocument()
    expect(
      await within(tour).findByText(
        welcome.tour.discover.illustration(
          formatList(mockCategories.slice(0, 3).map((category) => category.name)),
        ),
      ),
    ).toBeInTheDocument()
    expect(within(tour).getAllByText(me.displayName).length).toBeGreaterThan(0)
    expect(screen.getByRole('heading', { name: welcome.faq.title })).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()

    document.documentElement.dataset.theme = 'dark'
    expect(await axe(container)).toHaveNoViolations()
  })

  it('offers the plans without the free month once the member used it', async () => {
    const me = signInAs({ trialAvailable: false })
    renderApp('/')

    expect(await welcomeHeading(me.displayName)).toBeVisible()
    expect(screen.getByRole('link', { name: welcome.seePlans })).toHaveAttribute(
      'href',
      paths.plans,
    )
    expect(screen.queryByRole('link', { name: welcome.startTrial })).not.toBeInTheDocument()
    expect(screen.getByText(welcome.tour.plan.description(false))).toBeInTheDocument()
    expect(screen.queryByText(welcome.tour.plan.freeMonth)).not.toBeInTheDocument()
  })

  it("shows the landing's default categories when the categories fail to load", async () => {
    server.use(http.get('/api/v1/categories', () => new HttpResponse(null, { status: 500 })))
    signInAs()
    renderApp('/')

    const defaults = formatList(landing.categories.items.slice(0, 3))
    expect(
      await screen.findByText(welcome.tour.discover.illustration(defaults)),
    ).toBeInTheDocument()
  })

  it('shows the promotions to members with a membership', async () => {
    signInAs({ entitled: true, plan: 'PREMIUM' })

    renderApp('/')

    expect(
      await screen.findByRole('heading', { level: 2, name: discoveryCopy.feed.title }),
    ).toBeVisible()
    expect(screen.queryByText(welcome.lead)).not.toBeInTheDocument()
  })

  it('asks unverified members to verify their email', async () => {
    const me = signInAs({ emailVerified: false })

    renderApp('/')

    expect(await welcomeHeading(me.displayName)).toBeVisible()
    expect(screen.getByRole('link', { name: sessionCopy.memberHome.verify })).toHaveAttribute(
      'href',
      paths.verifyEmail,
    )
    expect(screen.queryByRole('link', { name: welcome.startTrial })).not.toBeInTheDocument()
  })
})
