import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { credentialCopy as copy } from '@/data/es-AR/credential'
import { paths } from '@/data/paths'
import { mockCredential, mockMe, mockSubscriber } from '@/mocks/data'
import { server } from '@/mocks/server'
import type { CredentialResponse } from '@/services/api-types'
import { renderApp, signInAs } from '@/test/renderApp'

const start = Date.parse('2026-12-02T15:00:00.000Z')
const pairs = [
  ['manzana', 'dorada'],
  ['tren', 'veloz'],
  ['nube', 'blanca'],
  ['río', 'sereno'],
]

// Answers a new credential per request, valid 45 s from the (fake) current time.
function serveCredentials() {
  const issued = { count: 0 }
  server.use(
    http.post('/api/v1/users/me/credential', () => {
      const words = pairs[issued.count % pairs.length]!
      issued.count += 1
      const credential: CredentialResponse = mockCredential({
        words,
        qrUrl: `https://clublibertador.com/r/v1.token${issued.count}.1796223645.c2ln`,
        expiresAt: new Date(Date.now() + 45_000).toISOString(),
      })
      return HttpResponse.json({ content: credential, metadata: {} }, { status: 201 })
    }),
  )
  return issued
}

function apiError(status: number, code: string) {
  return HttpResponse.json({ errors: [{ code, description: code }] }, { status })
}

async function renderCredential() {
  const view = renderApp(paths.credential)
  await screen.findByRole('heading', { level: 1, name: copy.title })
  return view
}

const advance = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms))

function setVisibility(state: DocumentVisibilityState) {
  Object.defineProperty(document, 'visibilityState', { configurable: true, value: state })
  document.dispatchEvent(new Event('visibilitychange', { bubbles: true }))
}

function setOnline(online: boolean) {
  vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(online)
  window.dispatchEvent(new Event(online ? 'online' : 'offline'))
}

beforeEach(() => {
  vi.useFakeTimers({ shouldAdvanceTime: true })
  vi.setSystemTime(start)
})

afterEach(() => {
  setOnline(true)
  Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'visible' })
  vi.useRealTimers()
})

describe('CredentialPage', () => {
  it('shows the QR, the two words, the member, a live clock and the countdown, full screen', async () => {
    serveCredentials()
    signInAs(mockSubscriber)
    const { container } = await renderCredential()

    expect(await screen.findByText('manzana dorada')).toBeVisible()
    expect(screen.getByRole('img', { name: copy.qrLabel('manzana dorada') })).toBeVisible()
    expect(screen.getByRole('heading', { name: mockSubscriber.displayName })).toBeVisible()
    expect(screen.getByText(copy.plan('Customer'))).toBeVisible()
    const clockText = screen.getByText(/^12:00:0\d$/)
    const shownTime = clockText.textContent
    expect(screen.getByRole('progressbar', { name: /^Se renueva en 2[45] s$/ })).toBeVisible()
    expect(screen.getByRole('link', { name: copy.close })).toHaveAttribute('href', paths.home)
    expect(screen.queryByRole('banner')).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()

    await advance(1000)

    expect(clockText).not.toHaveTextContent(shownTime!)
  })

  it('renews the credential every 25 seconds', async () => {
    const issued = serveCredentials()
    signInAs(mockSubscriber)
    await renderCredential()
    await screen.findByText('manzana dorada')

    await advance(24_000)
    expect(issued.count).toBe(1)
    await advance(1000)

    expect(await screen.findByText('tren veloz')).toBeVisible()
    expect(issued.count).toBe(2)
    await advance(25_000)
    expect(await screen.findByText('nube blanca')).toBeVisible()
  })

  it('renews when the page becomes visible again', async () => {
    const issued = serveCredentials()
    signInAs(mockSubscriber)
    await renderCredential()
    await screen.findByText('manzana dorada')

    setVisibility('hidden')
    await advance(40_000)
    expect(issued.count).toBe(1)
    setVisibility('visible')

    expect(await screen.findByText('tren veloz')).toBeVisible()
    expect(issued.count).toBe(2)
  })

  it('keeps the last credential until it expires while offline, then renews on reconnecting', async () => {
    const issued = serveCredentials()
    signInAs(mockSubscriber)
    await renderCredential()
    await screen.findByText('manzana dorada')

    setOnline(false)
    await advance(25_000)
    expect(screen.getByText('manzana dorada')).toBeVisible()
    expect(screen.getByText(copy.reconnecting)).toBeVisible()
    await advance(20_000)

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.offline.title)
    expect(screen.queryByText('manzana dorada')).not.toBeInTheDocument()
    expect(issued.count).toBe(1)
    setOnline(true)

    expect(await screen.findByText('tren veloz')).toBeVisible()
  })

  it('says it needs internet when the renewal fails with a network error', async () => {
    serveCredentials()
    signInAs(mockSubscriber)
    const { container } = await renderCredential()
    await screen.findByText('manzana dorada')
    server.use(http.post('/api/v1/users/me/credential', () => HttpResponse.error()))

    await advance(25_000)
    expect(await screen.findByText(copy.reconnecting)).toBeVisible()
    expect(screen.getByText('manzana dorada')).toBeVisible()
    await advance(20_000)

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.offline.title)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('explains a failure and retries on request', async () => {
    let failing = true
    server.use(
      http.post('/api/v1/users/me/credential', () =>
        failing ? apiError(503, 'credential_unavailable') : undefined,
      ),
    )
    signInAs(mockSubscriber)
    const { container } = await renderCredential()

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent(copy.error.title)
    expect(await axe(container)).toHaveNoViolations()
    failing = false
    await userEvent.click(within(alert).getByRole('button', { name: copy.error.retry }))

    expect(await screen.findByText('manzana dorada')).toBeVisible()
  })

  it('asks to wait after too many credentials', async () => {
    server.use(http.post('/api/v1/users/me/credential', () => apiError(429, 'rate_limited')))
    signInAs(mockSubscriber)
    await renderCredential()

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.error.rateLimited)
  })

  it('tells members without an active membership, without asking for a credential', async () => {
    const issued = serveCredentials()
    signInAs({ ...mockMe, isAdmin: true })
    const { container } = await renderCredential()

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.notEntitled.title)
    expect(screen.getByRole('link', { name: copy.notEntitled.action })).toHaveAttribute(
      'href',
      paths.membership,
    )
    expect(issued.count).toBe(0)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('believes the API when it says the membership is no longer active', async () => {
    server.use(
      http.post('/api/v1/users/me/credential', () => apiError(403, 'subscription_required')),
    )
    signInAs(mockSubscriber)
    await renderCredential()

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.notEntitled.title)
  })

  it('asks to verify the email first', async () => {
    signInAs({ ...mockSubscriber, emailVerified: false })
    await renderCredential()

    expect(await screen.findByRole('link', { name: copy.unverified.action })).toHaveAttribute(
      'href',
      paths.verifyEmail,
    )
  })

  it('keeps the screen on while visible and releases it when leaving', async () => {
    const sentinel = { released: false, release: vi.fn<() => Promise<void>>(async () => undefined) }
    const request = vi.fn<(type: string) => Promise<typeof sentinel>>(async () => sentinel)
    Object.defineProperty(navigator, 'wakeLock', { configurable: true, value: { request } })
    serveCredentials()
    signInAs(mockSubscriber)
    const { unmount } = await renderCredential()
    await screen.findByText('manzana dorada')

    expect(request).toHaveBeenCalledWith('screen')
    // The browser releases the lock when the page is hidden; it is requested again on return.
    sentinel.released = true
    setVisibility('hidden')
    setVisibility('visible')
    await waitFor(() => expect(request).toHaveBeenCalledTimes(2))

    unmount()
    expect(sentinel.release).toHaveBeenCalled()
    Reflect.deleteProperty(navigator, 'wakeLock')
  })

  it('shows a ticking bar instead of the turning ring with reduced motion', async () => {
    const matchMedia = vi.fn<(query: string) => object>((query) => ({
      matches: query.includes('reduce'),
      addEventListener: vi.fn<() => void>(),
      removeEventListener: vi.fn<() => void>(),
    }))
    vi.stubGlobal('matchMedia', matchMedia)
    serveCredentials()
    signInAs(mockSubscriber)
    const { container } = await renderCredential()
    await screen.findByText('manzana dorada')

    expect(container.querySelectorAll('[data-active="true"]')).toHaveLength(1)
    await advance(1000)
    expect(container.querySelectorAll('[data-active="true"]')).toHaveLength(2)
    vi.unstubAllGlobals()
  })
})
