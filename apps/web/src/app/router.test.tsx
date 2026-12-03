import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'

import { landing } from '@/data/es-AR/landing'
import { notFound } from '@/data/es-AR/notFound'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { paths } from '@/data/paths'
import { prelaunchConfig, recordRequests, renderApp } from '@/test/renderApp'

import {
  definePage,
  localPageRoutes,
  pageRoutes,
  pageRoutesFor,
  prelaunchPageRoutes,
  type RouteHandle,
} from './router'

describe('router', () => {
  it('renders the landing page inside the layout', async () => {
    renderApp('/')

    expect(await screen.findByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()
    expect(screen.getByRole('banner')).toBeInTheDocument()
  })

  it('renders NotFound for unknown paths and links back home', async () => {
    const { router } = renderApp('/no-existe')

    expect(await screen.findByRole('heading', { level: 1, name: notFound.title })).toBeVisible()
    await userEvent.click(screen.getByRole('link', { name: notFound.action }))

    expect(router.state.location.pathname).toBe('/')
    expect(await screen.findByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()
  })

  it('contains a failing lazy page in its local error boundary', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    const brokenPage = definePage({
      path: '/roto',
      access: 'public',
      load: () => Promise.reject(new Error('chunk failed')),
    })

    renderApp('/roto', { pages: [brokenPage, ...pageRoutes] })

    expect(
      await screen.findByRole('heading', { name: uiLabels.routeError.title }),
    ).toBeInTheDocument()
    expect(screen.getByRole('banner')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: uiLabels.routeError.retry })).toBeInTheDocument()
  })

  it('declares an access level on every page', () => {
    for (const route of [...pageRoutes, ...localPageRoutes]) {
      expect((route.handle as RouteHandle).access).toBeDefined()
    }
  })

  it('routes the local stand-ins only in the local environment', () => {
    const local = pageRoutesFor({ launchMode: 'LIVE', environment: 'local' })
    const n2a = pageRoutesFor({ launchMode: 'LIVE', environment: 'n2a' })

    expect(local.map((route) => route.path)).toContain(paths.devCheckout)
    expect(n2a.map((route) => route.path)).not.toContain(paths.devCheckout)
  })
})

describe('pre-launch router', () => {
  it('exposes only the landing, the legal pages and the 404 page', () => {
    expect(prelaunchPageRoutes.map((route) => route.path)).toEqual([
      paths.home,
      paths.terms,
      paths.privacy,
      '*',
    ])
  })

  it.each([paths.plans, paths.account, paths.callback])(
    'answers %s with the 404 page',
    async (path) => {
      renderApp(path, { config: prelaunchConfig })

      expect(await screen.findByRole('heading', { level: 1, name: notFound.title })).toBeVisible()
    },
  )

  it('renders the landing without calling /api', async () => {
    const requests = recordRequests()

    renderApp('/', { config: prelaunchConfig })

    expect(await screen.findByRole('heading', { level: 1, name: landing.hero.title })).toBeVisible()
    expect(await screen.findByText(landing.hero.prelaunchLead)).toBeVisible()
    expect(requests.filter((path) => path.startsWith('/api'))).toEqual([])
  })
})
