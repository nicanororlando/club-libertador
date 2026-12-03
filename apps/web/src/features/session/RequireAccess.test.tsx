import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { definePage, pageRoutes } from '@/app/router'
import { sessionCopy } from '@/data/es-AR/session'
import { mockRuntimeConfig } from '@/mocks/handlers'
import { auth0Mock } from '@/test/auth0Mock'
import { renderApp, signInAs } from '@/test/renderApp'

const memberArea = definePage({
  path: '/socios',
  access: 'subscriber',
  load: () => Promise.resolve({ default: () => <h1>Zona de socios</h1> }),
})
const pages = [memberArea, ...pageRoutes]

describe('RequireAccess', () => {
  it('starts the sign-in for visitors and returns them to the page', async () => {
    renderApp('/socios?tab=1', { pages })

    expect(
      await screen.findByRole('heading', { name: sessionCopy.signInRequired.title }),
    ).toBeVisible()
    await waitFor(() =>
      expect(auth0Mock.loginWithRedirect).toHaveBeenCalledWith(
        expect.objectContaining({ appState: { returnTo: '/socios?tab=1' } }),
      ),
    )
  })

  it('keeps a sign-in button with the options when sign-in is not configured', async () => {
    const { container } = renderApp('/socios', { pages, config: mockRuntimeConfig })

    expect(
      await screen.findByRole('heading', { name: sessionCopy.signInRequired.title }),
    ).toBeVisible()
    expect(screen.getByText(sessionCopy.signInHint)).toBeVisible()
    expect(auth0Mock.loginWithRedirect).not.toHaveBeenCalled()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('sends members with an unverified email to /verificar-email', async () => {
    signInAs({ emailVerified: false })

    const { router } = renderApp('/socios', { pages })

    expect(
      await screen.findByRole('heading', { name: sessionCopy.verifyEmail.title }),
    ).toBeVisible()
    expect(router.state.location.pathname).toBe('/verificar-email')
  })

  it('sends members without a membership to /planes', async () => {
    signInAs({ entitled: false })

    const { router } = renderApp('/socios', { pages })

    await waitFor(() => expect(router.state.location.pathname).toBe('/planes'))
  })

  it('shows the page to entitled members', async () => {
    signInAs({ entitled: true, plan: 'CUSTOMER' })

    renderApp('/socios', { pages })

    expect(await screen.findByRole('heading', { name: 'Zona de socios' })).toBeVisible()
  })
})
