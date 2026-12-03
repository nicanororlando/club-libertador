import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { sessionCopy } from '@/data/es-AR/session'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { paths, signInPath } from '@/data/paths'
import { browserLocation } from '@/lib/browserLocation'
import { mockMe } from '@/mocks/data'
import { server } from '@/mocks/server'
import { localConfig, renderApp, signInLocallyAs } from '@/test/renderApp'

// The home of a member without a membership welcomes them.
const greeting = `${welcomeCopy.hello(mockMe.displayName)} ${welcomeCopy.title}`

function tokenResponse(accessToken: string, expiresIn = 900) {
  return HttpResponse.json({ content: { accessToken, expiresIn }, metadata: {} })
}

// Answers the session route with each token in turn and counts the calls.
function sessionTokens(...tokens: [string, number?][]) {
  const calls = { count: 0 }
  server.use(
    http.post('/api/dev-auth/session', () => {
      const [token, expiresIn] = tokens[Math.min(calls.count, tokens.length - 1)] ?? ['none']
      calls.count += 1
      return tokenResponse(token, expiresIn)
    }),
  )
  return calls
}

function rejectToken(token: string) {
  server.use(
    http.get('/api/v1/users/me', ({ request }) =>
      request.headers.get('Authorization') === `Bearer ${token}`
        ? HttpResponse.json(
            { errors: [{ code: 'unauthorized', description: 'x' }] },
            { status: 401 },
          )
        : HttpResponse.json({ content: mockMe, metadata: {} }),
    ),
  )
}

function spyOnNavigation() {
  return vi.spyOn(browserLocation, 'assign').mockImplementation(() => undefined)
}

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
  window.history.replaceState(null, '', '/')
})

describe('local session', () => {
  it('restores the session from its cookie and calls the API with the access token', async () => {
    const authorization: (string | null)[] = []
    signInLocallyAs()
    server.use(
      http.get('/api/v1/users/me', ({ request }) => {
        authorization.push(request.headers.get('Authorization'))
        return HttpResponse.json({ content: mockMe, metadata: {} })
      }),
    )

    renderApp('/', { config: localConfig })

    expect(await screen.findByRole('heading', { name: greeting })).toBeVisible()
    expect(authorization[0]).toBe('Bearer dev-access-token')
  })

  it('sends visitors to the sign-in page with the page to return to', async () => {
    const navigate = spyOnNavigation()
    window.history.replaceState(null, '', paths.plans)
    renderApp(paths.plans, { config: localConfig })

    const banner = await screen.findByRole('banner')
    await userEvent.click(await within(banner).findByRole('button', { name: sessionCopy.signIn }))

    expect(navigate).toHaveBeenCalledWith(signInPath(paths.plans))
    expect(signInPath(paths.plans)).toBe('/ingresar?returnTo=%2Fplanes')
  })

  it('renews a rejected token once and retries', async () => {
    const calls = sessionTokens(['first'], ['second'])
    rejectToken('first')

    renderApp('/', { config: localConfig })

    expect(await screen.findByRole('heading', { name: greeting })).toBeVisible()
    expect(calls.count).toBe(2)
  })

  it('signs out and goes to sign in when the renewed token is rejected too', async () => {
    const navigate = spyOnNavigation()
    let signOuts = 0
    sessionTokens(['first'], ['second'])
    server.use(
      http.get('/api/v1/users/me', () =>
        HttpResponse.json(
          { errors: [{ code: 'unauthorized', description: 'x' }] },
          { status: 401 },
        ),
      ),
      http.post('/api/dev-auth/sign-out', () => {
        signOuts += 1
        return new HttpResponse(null, { status: 204 })
      }),
    )
    window.history.replaceState(null, '', paths.account)

    renderApp(paths.account, { config: localConfig })

    await waitFor(() => expect(navigate).toHaveBeenCalledWith(signInPath(paths.account)))
    expect(signOuts).toBe(1)
  })

  it('signs out to the farewell page, without renewing, when the account was deleted', async () => {
    const navigate = spyOnNavigation()
    let signOuts = 0
    const calls = sessionTokens(['first'], ['second'])
    server.use(
      http.get('/api/v1/users/me', () =>
        HttpResponse.json(
          { errors: [{ code: 'account_deleted', description: 'x' }] },
          { status: 401 },
        ),
      ),
      http.post('/api/dev-auth/sign-out', () => {
        signOuts += 1
        return new HttpResponse(null, { status: 204 })
      }),
    )

    renderApp(paths.account, { config: localConfig })

    await waitFor(() => expect(navigate).toHaveBeenCalledWith(paths.accountDeleted))
    expect(signOuts).toBe(1)
    expect(calls.count).toBe(1)
  })

  it('renews the token a minute before it expires', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    signInLocallyAs()
    const calls = sessionTokens(['first', 61], ['second', 900])
    renderApp('/', { config: localConfig })
    expect(await screen.findByRole('heading', { name: greeting })).toBeVisible()
    expect(calls.count).toBe(1)

    await vi.advanceTimersByTimeAsync(1000)

    await waitFor(() => expect(calls.count).toBe(2))
  })

  it('signs out through the API and leaves the page', async () => {
    const navigate = spyOnNavigation()
    let signedOut = false
    signInLocallyAs()
    server.use(
      http.post('/api/dev-auth/sign-out', () => {
        signedOut = true
        return new HttpResponse(null, { status: 204 })
      }),
    )
    renderApp('/', { config: localConfig })

    await userEvent.click(
      await screen.findByRole('button', { name: new RegExp(mockMe.displayName) }),
    )
    // jsdom keeps the closed popover's content hidden.
    act(() => screen.getByRole('button', { name: sessionCopy.signOut, hidden: true }).click())

    await waitFor(() => expect(navigate).toHaveBeenCalledWith(paths.home))
    expect(signedOut).toBe(true)
  })
})
