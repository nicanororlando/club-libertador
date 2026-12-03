import { act, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'

import { definePage, pageRoutes } from '@/app/router'
import { sessionCopy } from '@/data/es-AR/session'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { paths } from '@/data/paths'
import { server } from '@/mocks/server'
import { auth0Mock } from '@/test/auth0Mock'
import { renderApp, signInAs, signInConfig } from '@/test/renderApp'

import { safeReturnTo } from './returnTo'
import { useSession } from './sessionContext'

describe('Auth0 session', () => {
  it('configures Auth0 from /config.json with memory tokens and refresh rotation', () => {
    renderApp('/')

    expect(auth0Mock.providerProps).toMatchObject({
      domain: signInConfig.auth0Domain,
      clientId: signInConfig.auth0ClientId,
      authorizationParams: {
        audience: signInConfig.auth0Audience,
        redirect_uri: `${window.location.origin}/callback`,
        ui_locales: 'es',
      },
      cacheLocation: 'memory',
      useRefreshTokens: true,
      useRefreshTokensFallback: true,
    })
  })

  it('calls the API with the access token of the signed-in member', async () => {
    const authorization: (string | null)[] = []
    const me = signInAs()
    server.use(
      http.get('/api/v1/users/me', ({ request }) => {
        authorization.push(request.headers.get('Authorization'))
        return HttpResponse.json({ content: me, metadata: {} })
      }),
    )

    renderApp('/')

    expect(
      await screen.findByRole('heading', {
        name: `${welcomeCopy.hello(me.displayName)} ${welcomeCopy.title}`,
      }),
    ).toBeVisible()
    expect(authorization[0]).toBe('Bearer test-access-token')
  })

  it('signs in again, returning to the same page, when the API rejects the token', async () => {
    auth0Mock.state = { isLoading: false, isAuthenticated: true, error: undefined }
    server.use(
      http.get('/api/v1/users/me', () =>
        HttpResponse.json(
          { errors: [{ code: 'unauthorized', description: 'x' }] },
          { status: 401 },
        ),
      ),
    )
    window.history.replaceState(null, '', '/cuenta')

    renderApp('/cuenta')

    await waitFor(() =>
      expect(auth0Mock.loginWithRedirect).toHaveBeenCalledWith(
        expect.objectContaining({ appState: { returnTo: '/cuenta' } }),
      ),
    )
    window.history.replaceState(null, '', '/')
  })

  it('signs out to the farewell page when the API says the account was deleted', async () => {
    auth0Mock.state = { isLoading: false, isAuthenticated: true, error: undefined }
    server.use(
      http.get('/api/v1/users/me', () =>
        HttpResponse.json(
          { errors: [{ code: 'account_deleted', description: 'x' }] },
          { status: 401 },
        ),
      ),
    )

    renderApp(paths.account)

    await waitFor(() =>
      expect(auth0Mock.logout).toHaveBeenCalledWith({
        logoutParams: { returnTo: `${window.location.origin}${paths.accountDeleted}` },
      }),
    )
    expect(auth0Mock.loginWithRedirect).not.toHaveBeenCalled()
  })

  it('returns to the page where the sign-in started after the callback', async () => {
    auth0Mock.state = { isLoading: true, isAuthenticated: false, error: undefined }
    const { router } = renderApp(paths.callback)
    expect(await screen.findByText(sessionCopy.callback.loading)).toBeInTheDocument()

    signInAs()
    // The SDK finishes the callback: it reports the app state and then the signed-in session.
    act(() => auth0Mock.providerProps?.onRedirectCallback?.({ returnTo: '/planes?plan=BUSINESS' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/planes'))
    expect(router.state.location.search).toBe('?plan=BUSINESS')
  })

  it('offers to sign in again when the callback fails', async () => {
    auth0Mock.state = {
      isLoading: false,
      isAuthenticated: false,
      error: new Error('invalid_state'),
    }

    renderApp(paths.callback)

    expect(
      await screen.findByRole('heading', { name: sessionCopy.callback.errorTitle }),
    ).toBeVisible()
    act(() => screen.getByRole('button', { name: sessionCopy.callback.retry }).click())
    expect(auth0Mock.loginWithRedirect).toHaveBeenCalledOnce()
  })
})

function GoogleProbe() {
  const { signIn } = useSession()
  return (
    <button type="button" onClick={() => void signIn('/planes', { connection: 'google-oauth2' })}>
      Google
    </button>
  )
}

describe('Auth0 sign-in options', () => {
  const probePage = definePage({
    path: '/google',
    access: 'public',
    load: () => Promise.resolve({ default: GoogleProbe }),
  })

  it('goes straight to an Auth0 connection when the sign-in names one', async () => {
    renderApp('/google', { pages: [probePage, ...pageRoutes] })

    await userEvent.click(await screen.findByRole('button', { name: 'Google' }))

    expect(auth0Mock.loginWithRedirect).toHaveBeenCalledWith({
      appState: { returnTo: '/planes' },
      authorizationParams: { connection: 'google-oauth2' },
    })
  })
})

describe('safeReturnTo', () => {
  it('keeps same-origin paths and rejects anything else', () => {
    expect(safeReturnTo('/planes?plan=CUSTOMER')).toBe('/planes?plan=CUSTOMER')
    expect(safeReturnTo('https://evil.example/')).toBe('/')
    expect(safeReturnTo('//evil.example/')).toBe('/')
    expect(safeReturnTo('/\\evil.example')).toBe('/')
    expect(safeReturnTo(undefined)).toBe('/')
  })

  it.each(['/\t/evil.example', '/\n/evil.example', 'javascript:alert(1)', 'data:text/html,x'])(
    'rejects what only looks like a path (%j)',
    (value) => {
      expect(safeReturnTo(value)).toBe('/')
    },
  )
})
