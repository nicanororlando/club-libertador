import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { AppProviders } from '@/app/AppProviders'
import { createQueryClient } from '@/app/queryClient'
import { footer } from '@/data/es-AR/footer'
import { profileNavigation } from '@/data/es-AR/navigation'
import { sessionCopy } from '@/data/es-AR/session'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { paths } from '@/data/paths'
import { sectionIds } from '@/data/sectionIds'
import { mockRuntimeConfig } from '@/mocks/handlers'
import type { RuntimeConfig } from '@/services/config'
import { auth0Mock } from '@/test/auth0Mock'
import { prelaunchConfig, sessionProviderFor, signInAs, signInConfig } from '@/test/renderApp'

import { AppLayout } from './AppLayout'

function renderLayout(config: RuntimeConfig = signInConfig) {
  const router = createMemoryRouter(
    [{ element: <AppLayout />, children: [{ path: '/', element: <h1>Página</h1> }] }],
    { initialEntries: ['/'] },
  )
  return render(
    <AppProviders
      config={config}
      sessionProvider={sessionProviderFor(config)}
      queryClient={createQueryClient({ retryDelay: 0 })}
    >
      <RouterProvider router={router} />
    </AppProviders>,
  )
}

function navigationLinks(name: string) {
  return within(screen.getByRole('navigation', { name }))
    .getAllByRole('link')
    .map((link) => link.textContent)
}

describe('AppLayout', () => {
  it('renders the landmarks around the page', () => {
    renderLayout()

    expect(screen.getByRole('banner')).toBeInTheDocument()
    expect(screen.getByRole('main')).toHaveAttribute('id', sectionIds.mainContent)
    expect(screen.getByRole('main')).toHaveTextContent('Página')
    expect(screen.getByRole('contentinfo')).toHaveTextContent(footer.tagline)
    expect(screen.getByRole('link', { name: uiLabels.homeLink })).toHaveAttribute('href', '/')
  })

  it('starts with a skip link to the main content', () => {
    renderLayout()

    const skipLink = screen.getAllByRole('link')[0]
    expect(skipLink).toHaveAccessibleName(uiLabels.skipLink)
    expect(skipLink).toHaveAttribute('href', `#${sectionIds.mainContent}`)
  })

  it('marks the current page in the desktop and mobile navigation', () => {
    renderLayout()

    for (const name of [uiLabels.primaryNavigation, uiLabels.mobileNavigation]) {
      const navigation = screen.getByRole('navigation', { name })
      const current = navigation.querySelector('[aria-current="page"]')
      expect(current).toHaveTextContent('Inicio')
    }
  })

  it('links the legal pages from the footer', () => {
    renderLayout()

    const legal = within(screen.getByRole('navigation', { name: footer.legalNavigation }))
    for (const link of footer.links) {
      expect(legal.getByRole('link', { name: link.label })).toHaveAttribute('href', link.to)
    }
  })

  it('shows Inicio, Planes and Ingresar to visitors', async () => {
    renderLayout()

    expect(navigationLinks(uiLabels.primaryNavigation)).toEqual(['Inicio', 'Planes'])
    expect(navigationLinks(uiLabels.mobileNavigation)).toEqual(['Inicio', 'Planes'])
    await userEvent.click(screen.getByRole('button', { name: sessionCopy.signIn }))

    expect(auth0Mock.loginWithRedirect).toHaveBeenCalledWith(
      expect.objectContaining({ appState: { returnTo: '/' } }),
    )
  })

  it('links the "Botón de baja" from the footer', () => {
    renderLayout()

    expect(screen.getByRole('link', { name: 'Botón de baja' })).toHaveAttribute(
      'href',
      paths.membershipCancel,
    )
  })

  it('shows "Mi comercio" to members with a business plan', async () => {
    signInAs({ plan: 'BUSINESS', entitled: true })
    renderLayout()

    await screen.findAllByRole('link', { name: 'Mi comercio' })
    expect(navigationLinks(uiLabels.primaryNavigation)).toEqual([
      'Inicio',
      'Credencial',
      'Mi comercio',
    ])
    expect(navigationLinks(uiLabels.mobileNavigation)).toEqual([
      'Inicio',
      'Credencial',
      'Mi comercio',
    ])
  })

  it('shows members their navigation and a profile menu with Mi cuenta and Salir', async () => {
    const me = signInAs()
    renderLayout()

    const profile = await screen.findByRole('button', { name: new RegExp(me.displayName) })
    expect(navigationLinks(uiLabels.primaryNavigation)).toEqual(['Inicio'])
    expect(screen.queryByRole('button', { name: sessionCopy.signIn })).not.toBeInTheDocument()
    expect(profile).toHaveAttribute('aria-expanded', 'false')
    // jsdom has no popovers: the closed menu's items are only reachable as hidden elements.
    for (const item of profileNavigation) {
      expect(screen.getByRole('link', { name: item.label, hidden: true })).toHaveAttribute(
        'href',
        item.to,
      )
    }
    expect(profileNavigation.map((item) => item.to)).toEqual([paths.account, paths.membership])

    await userEvent.click(screen.getByRole('button', { name: sessionCopy.signOut, hidden: true }))

    expect(auth0Mock.logout).toHaveBeenCalledWith({
      logoutParams: { returnTo: `${window.location.origin}/` },
    })
  })

  it('explains that sign-in is not configured instead of failing', async () => {
    renderLayout(mockRuntimeConfig)

    await userEvent.click(screen.getByRole('button', { name: sessionCopy.signIn }))

    expect(screen.getByRole('status')).toHaveTextContent(sessionCopy.notices.signInUnavailable)
    expect(auth0Mock.loginWithRedirect).not.toHaveBeenCalled()
    await userEvent.click(screen.getByRole('button', { name: sessionCopy.notices.dismiss }))
    expect(screen.getByRole('status')).toBeEmptyDOMElement()
  })

  it('shows "Muy pronto" instead of Ingresar before launch', () => {
    renderLayout(prelaunchConfig)

    expect(screen.getByText(sessionCopy.comingSoon)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: sessionCopy.signIn })).not.toBeInTheDocument()
    expect(navigationLinks(uiLabels.primaryNavigation)).toEqual(['Inicio'])
  })

  it('has no accessibility violations for visitors', async () => {
    const { container } = renderLayout()

    expect(await axe(container)).toHaveNoViolations()
  })

  it('has no accessibility violations for members', async () => {
    const me = signInAs()
    const { container } = renderLayout()
    await screen.findByRole('button', { name: new RegExp(me.displayName) })

    expect(await axe(container)).toHaveNoViolations()
  })

  it('has no accessibility violations with the sign-in notice', async () => {
    const { container } = renderLayout(mockRuntimeConfig)
    await userEvent.click(screen.getByRole('button', { name: sessionCopy.signIn }))

    expect(await axe(container)).toHaveNoViolations()
  })
})
