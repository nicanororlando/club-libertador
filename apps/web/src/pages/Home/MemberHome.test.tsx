import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeAll, describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { credentialCopy } from '@/data/es-AR/credential'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { sessionCopy } from '@/data/es-AR/session'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { FEED_PARAMS, paths, promotionPath } from '@/data/paths'
import { mockPreferences, mockPromotions, mockSubscriber } from '@/mocks/data'
import { server } from '@/mocks/server'
import type { PromotionSummary } from '@/services/api-types'
import { renderApp, signInAs } from '@/test/renderApp'

const copy = discoveryCopy.feed

// Records the query string of every feed request.
function recordFeedQueries(): URLSearchParams[] {
  const queries: URLSearchParams[] = []
  server.events.on('request:start', ({ request }) => {
    const url = new URL(request.url)
    if (url.pathname === '/api/v1/promotions') queries.push(url.searchParams)
  })
  return queries
}

function servePromotions(promotions: PromotionSummary[], pageSize = 20) {
  server.use(
    http.get('/api/v1/promotions', ({ request }) => {
      const offset = Number(new URL(request.url).searchParams.get('offset'))
      return HttpResponse.json({
        content: promotions.slice(offset, offset + pageSize),
        metadata: { pagination: { offset, limit: pageSize, total: promotions.length } },
      })
    }),
  )
}

async function renderFeed(path: string = paths.home) {
  signInAs(mockSubscriber)
  const view = renderApp(path)
  await screen.findByRole('heading', { level: 2, name: copy.title })
  return view
}

function cardTitles(): string[] {
  return screen.getAllByRole('article').map((card) => within(card).getByRole('heading').textContent)
}

// Loads the lazy page chunk once, so the first test doesn't pay for its transform.
beforeAll(async () => {
  await import('./HomePage')
})

describe('member home feed', () => {
  it('shows image-first cards linking to the detail, the first image loading first', async () => {
    const { container } = await renderFeed()

    const firstCard = await screen.findByRole('link', { name: mockPromotions[0]?.title })
    expect(firstCard).toHaveAttribute('href', promotionPath(mockPromotions[0]?.id ?? ''))
    expect(cardTitles()).toEqual(mockPromotions.map((promotion) => promotion.title))
    const images = container.querySelectorAll('article img')
    expect(images[0]).toHaveAttribute('fetchpriority', 'high')
    expect(images[0]).not.toHaveAttribute('loading')
    expect(images[1]).not.toHaveAttribute('loading')
    expect(images[2]).toHaveAttribute('loading', 'lazy')
    expect(images[2]).toHaveAttribute('srcset', expect.stringContaining('w_1200'))
    expect(images[2]).toHaveAttribute('width', '600')
    expect(screen.getByText(copy.count(3, 3))).toBeVisible()
    expect(
      screen.getByRole('heading', { name: sessionCopy.memberHome.greeting('Ana Pérez') }),
    ).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('searches on the server once typing stops and keeps the search in the URL', async () => {
    const queries = recordFeedQueries()
    const { router } = await renderFeed()
    await screen.findByRole('link', { name: mockPromotions[0]?.title })

    await userEvent.type(screen.getByRole('searchbox', { name: copy.searchLabel }), 'cafe')

    await waitFor(() => expect(cardTitles()).toEqual([mockPromotions[2]?.title]))
    expect(queries.filter((query) => query.has('q')).map((query) => query.get('q'))).toEqual([
      'cafe',
    ])
    expect(router.state.location.search).toBe(`?${FEED_PARAMS.query}=cafe`)
  })

  it('filters by category with the chips', async () => {
    const { router, container } = await renderFeed()
    const all = await screen.findByRole('button', { name: copy.allCategories })
    expect(all).toHaveAttribute('aria-pressed', 'true')

    await userEvent.click(screen.getByRole('button', { name: 'Indumentaria' }))

    await waitFor(() => expect(cardTitles()).toEqual([mockPromotions[1]?.title]))
    expect(screen.getByRole('button', { name: 'Indumentaria' })).toHaveAttribute(
      'aria-pressed',
      'true',
    )
    expect(router.state.location.search).toBe(`?${FEED_PARAMS.category}=cat_03`)
    expect(await axe(container)).toHaveNoViolations()
  })

  it("shows the member's favorite categories first, in the member's order", async () => {
    server.use(
      http.get('/api/v1/users/me/preferences', () =>
        HttpResponse.json({
          content: { ...mockPreferences, favoriteCategoryIds: ['cat_04', 'cat_missing', 'cat_02'] },
          metadata: {},
        }),
      ),
    )
    await renderFeed()
    const chips = within(await screen.findByRole('group', { name: copy.categories }))

    await waitFor(() =>
      expect(chips.getAllByRole('button').map((chip) => chip.textContent)).toEqual([
        copy.allCategories,
        'Salud',
        'Restaurantes',
        'Supermercados',
        'Indumentaria',
      ]),
    )
  })

  it('reads the filters from the URL and explains an empty category', async () => {
    const { container } = await renderFeed(`${paths.home}?${FEED_PARAMS.category}=cat_04`)

    expect(await screen.findByText(copy.emptyCategory)).toBeVisible()
    expect(screen.getByRole('button', { name: 'Salud' })).toHaveAttribute('aria-pressed', 'true')
    expect(await axe(container)).toHaveNoViolations()
  })

  it('says when a search finds nothing and clears the filters', async () => {
    const { router } = await renderFeed(`${paths.home}?${FEED_PARAMS.query}=zapatos`)

    expect(await screen.findByText(copy.noResults('zapatos'))).toBeVisible()
    expect(screen.getByRole('searchbox', { name: copy.searchLabel })).toHaveValue('zapatos')
    await userEvent.click(screen.getByRole('button', { name: copy.clearFilters }))

    expect(await screen.findByRole('link', { name: mockPromotions[0]?.title })).toBeVisible()
    expect(screen.getByRole('searchbox', { name: copy.searchLabel })).toHaveValue('')
    expect(router.state.location.search).toBe('')
  })

  it('says when there are no promotions yet', async () => {
    servePromotions([])
    await renderFeed()

    expect(await screen.findByText(copy.empty)).toBeVisible()
    expect(screen.queryByRole('button', { name: copy.clearFilters })).not.toBeInTheDocument()
  })

  it('loads more promotions with a button', async () => {
    const many = Array.from({ length: 3 }, (_, page) =>
      mockPromotions.map((promotion) => ({ ...promotion, id: `${promotion.id}-${page}` })),
    ).flat()
    servePromotions(many, 4)
    await renderFeed()
    expect(await screen.findByText(copy.count(4, 9))).toBeVisible()

    await userEvent.click(screen.getByRole('button', { name: copy.loadMore }))
    expect(await screen.findByText(copy.count(8, 9))).toBeVisible()
    await userEvent.click(screen.getByRole('button', { name: copy.loadMore }))

    expect(await screen.findByText(copy.count(9, 9))).toBeVisible()
    expect(screen.getAllByRole('article')).toHaveLength(9)
    expect(screen.queryByRole('button', { name: copy.loadMore })).not.toBeInTheDocument()
  })

  it('shows an error with a retry when the feed fails', async () => {
    let failing = true
    server.use(
      http.get('/api/v1/promotions', () =>
        failing ? new HttpResponse(null, { status: 500 }) : undefined,
      ),
    )
    const { container } = await renderFeed()

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.loadError)
    expect(await axe(container)).toHaveNoViolations()
    failing = false
    await userEvent.click(screen.getByRole('button', { name: copy.retry }))

    expect(await screen.findByRole('link', { name: mockPromotions[0]?.title })).toBeVisible()
  })

  it('links the plans when the API says the membership ended', async () => {
    server.use(
      http.get('/api/v1/promotions', () =>
        HttpResponse.json(
          { errors: [{ code: 'subscription_required', description: 'x' }] },
          { status: 403 },
        ),
      ),
    )
    await renderFeed()

    expect(
      await screen.findByRole('heading', { name: discoveryCopy.subscriptionRequired.title }),
    ).toBeVisible()
    expect(
      screen.getByRole('link', { name: discoveryCopy.subscriptionRequired.action }),
    ).toHaveAttribute('href', paths.plans)
  })

  it('hides the category chips when the categories fail to load', async () => {
    server.use(http.get('/api/v1/categories', () => new HttpResponse(null, { status: 500 })))
    await renderFeed()

    expect(await screen.findByRole('link', { name: mockPromotions[0]?.title })).toBeVisible()
    expect(screen.queryByRole('button', { name: copy.allCategories })).not.toBeInTheDocument()
  })

  it('shows the feed to admins without a membership, without the credential', async () => {
    signInAs({ isAdmin: true })
    renderApp(paths.home)

    expect(await screen.findByRole('link', { name: mockPromotions[0]?.title })).toBeVisible()
    expect(
      screen.queryByRole('link', { name: credentialCopy.shortcut.action }),
    ).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Credencial' })).not.toBeInTheDocument()
  })

  it('offers the live credential to members with access, on the home and in the navigation', async () => {
    const { container } = await renderFeed()

    expect(screen.getByRole('link', { name: credentialCopy.shortcut.action })).toHaveAttribute(
      'href',
      paths.credential,
    )
    expect(screen.getAllByRole('link', { name: 'Credencial' })[0]).toHaveAttribute(
      'href',
      paths.credential,
    )
    expect(await axe(container)).toHaveNoViolations()
  })
})

describe('member home welcome card', () => {
  const card = welcomeCopy.memberCard

  it('welcomes a new member with three tips and the credential until they close it', async () => {
    const { container, unmount } = await renderFeed()

    const welcome = screen.getByRole('region', { name: card.title })
    for (const tip of card.tips) expect(within(welcome).getByText(tip.title)).toBeVisible()
    expect(within(welcome).getByRole('link', { name: card.showCredential })).toHaveAttribute(
      'href',
      paths.credential,
    )
    expect(await axe(container)).toHaveNoViolations()
    document.documentElement.dataset.theme = 'dark'
    expect(await axe(container)).toHaveNoViolations()

    await userEvent.click(within(welcome).getByRole('button', { name: card.dismiss }))

    expect(screen.queryByRole('region', { name: card.title })).not.toBeInTheDocument()
    expect(
      screen.getByRole('heading', { level: 1, name: sessionCopy.memberHome.greeting('Ana Pérez') }),
    ).toHaveFocus()
    expect(screen.getByRole('heading', { name: credentialCopy.shortcut.title })).toBeVisible()
    unmount()

    await renderFeed()
    expect(screen.queryByRole('region', { name: card.title })).not.toBeInTheDocument()
  })

  it('remembers the dismissal per member', async () => {
    const first = await renderFeed()
    await userEvent.click(screen.getByRole('button', { name: card.dismiss }))
    first.unmount()

    signInAs({ ...mockSubscriber, id: 'mem_otro', displayName: 'Beto Gómez' })
    renderApp(paths.home)

    expect(await screen.findByRole('region', { name: card.title })).toBeVisible()
  })

  it('is not shown to admins without a membership', async () => {
    signInAs({ isAdmin: true })
    renderApp(paths.home)

    expect(await screen.findByRole('link', { name: mockPromotions[0]?.title })).toBeVisible()
    expect(screen.queryByRole('region', { name: card.title })).not.toBeInTheDocument()
  })
})
