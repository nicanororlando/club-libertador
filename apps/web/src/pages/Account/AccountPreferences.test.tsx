import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { accountCopy } from '@/data/es-AR/account'
import { paths } from '@/data/paths'
import { UI_PREFERENCES_KEY } from '@/features/preferences/uiPreferences'
import { mockPreferences } from '@/mocks/data'
import { server } from '@/mocks/server'
import type { PreferencesResponse } from '@/services/api-types'
import { renderApp, signInAs } from '@/test/renderApp'

const copy = accountCopy.preferences
const pushCopy = copy.notifications
const root = document.documentElement

function servePreferences(preferences: Partial<PreferencesResponse> = {}) {
  server.use(
    http.get('/api/v1/users/me/preferences', () =>
      HttpResponse.json({ content: { ...mockPreferences, ...preferences }, metadata: {} }),
    ),
  )
}

// Records the body of every PUT /users/me/preferences.
function recordSaves(): unknown[] {
  const bodies: unknown[] = []
  server.events.on('request:start', async ({ request }) => {
    if (request.method === 'PUT' && request.url.endsWith('/api/v1/users/me/preferences')) {
      bodies.push(await request.clone().json())
    }
  })
  return bodies
}

async function renderPreferences() {
  signInAs()
  const view = renderApp(paths.account)
  const card = await screen.findByRole('heading', { level: 2, name: copy.title })
  await screen.findByRole('group', { name: copy.theme.legend })
  return { ...view, card }
}

const subscriptionJson = {
  endpoint: 'https://fcm.googleapis.com/fcm/send/abc',
  keys: { p256dh: 'BPublicKey', auth: 'AuthSecret' },
}

interface PushStub {
  permission?: NotificationPermission
  answer?: NotificationPermission
  subscribed?: boolean
}

// A browser that can receive push: a service worker registration, PushManager and Notification.
function stubPushBrowser({
  permission = 'default',
  answer = 'granted',
  subscribed,
}: PushStub = {}) {
  const subscription = {
    endpoint: subscriptionJson.endpoint,
    toJSON: () => subscriptionJson,
    unsubscribe: vi.fn<() => Promise<boolean>>(() => {
      current = null
      return Promise.resolve(true)
    }),
  }
  let current: typeof subscription | null = subscribed ? subscription : null
  const pushManager = {
    getSubscription: vi.fn<() => Promise<typeof subscription | null>>(() =>
      Promise.resolve(current),
    ),
    subscribe: vi.fn<(options: PushSubscriptionOptionsInit) => Promise<typeof subscription>>(() => {
      current = subscription
      return Promise.resolve(subscription)
    }),
  }
  const registration = { pushManager }
  Object.defineProperty(navigator, 'serviceWorker', {
    configurable: true,
    value: {
      getRegistration: () => Promise.resolve(registration),
      ready: Promise.resolve(registration),
    },
  })
  const notification = {
    permission,
    requestPermission: vi.fn<() => Promise<NotificationPermission>>(() => {
      notification.permission = answer
      return Promise.resolve(answer)
    }),
  }
  vi.stubGlobal('Notification', notification)
  vi.stubGlobal('PushManager', {})
  return { pushManager, subscription, requestPermission: notification.requestPermission }
}

afterEach(() => {
  vi.unstubAllGlobals()
  Reflect.deleteProperty(navigator, 'serviceWorker')
})

describe('account preferences', () => {
  it('shows the saved preferences', async () => {
    servePreferences({ theme: 'DARK', favoriteCategoryIds: ['cat_02'] })
    const { container } = await renderPreferences()

    expect(await screen.findByRole('radio', { name: copy.theme.options.DARK })).toBeChecked()
    expect(screen.getByRole('radio', { name: copy.textSize.options.NORMAL })).toBeChecked()
    expect(await screen.findByRole('button', { name: 'Restaurantes' })).toHaveAttribute(
      'aria-pressed',
      'true',
    )
    expect(screen.getByRole('button', { name: 'Salud' })).toHaveAttribute('aria-pressed', 'false')
    expect(await axe(container)).toHaveNoViolations()
  })

  it('applies the saved theme and text size to the page and keeps them for the next visit', async () => {
    servePreferences({ theme: 'DARK', textSize: 'LARGE' })
    await renderPreferences()

    await waitFor(() => expect(root.dataset.theme).toBe('dark'))
    expect(root.dataset.textSize).toBe('large')
    expect(JSON.parse(localStorage.getItem(UI_PREFERENCES_KEY) ?? '{}')).toEqual({
      theme: 'DARK',
      textSize: 'LARGE',
    })
  })

  it('applies a new theme at once and saves every preference', async () => {
    const saves = recordSaves()
    await renderPreferences()

    await userEvent.click(screen.getByRole('radio', { name: copy.theme.options.DARK }))

    expect(root.dataset.theme).toBe('dark')
    expect(await screen.findByText(copy.saved)).toBeVisible()
    expect(saves).toEqual([{ ...mockPreferences, theme: 'DARK' }])

    await userEvent.click(screen.getByRole('radio', { name: /Como el dispositivo/ }))
    await waitFor(() => expect(root.dataset.theme).toBeUndefined())
  })

  it('makes the text larger', async () => {
    await renderPreferences()

    await userEvent.click(screen.getByRole('radio', { name: copy.textSize.options.LARGE }))

    expect(root.dataset.textSize).toBe('large')
  })

  it('saves the favorite categories in the order they were chosen', async () => {
    const saves = recordSaves()
    await renderPreferences()

    await userEvent.click(await screen.findByRole('button', { name: 'Salud' }))
    await userEvent.click(screen.getByRole('button', { name: 'Restaurantes' }))
    await userEvent.click(screen.getByRole('button', { name: 'Salud' }))

    await waitFor(() => expect(saves).toHaveLength(3))
    expect(saves.map((body) => (body as PreferencesResponse).favoriteCategoryIds)).toEqual([
      ['cat_04'],
      ['cat_04', 'cat_02'],
      ['cat_02'],
    ])
  })

  it('stops at ten favorite categories', async () => {
    const categories = Array.from({ length: 11 }, (_, index) => ({
      id: `cat_${index}`,
      name: `Rubro ${index}`,
      sortOrder: index,
    }))
    server.use(
      http.get('/api/v1/categories', () =>
        HttpResponse.json({ content: categories, metadata: {} }),
      ),
    )
    servePreferences({
      favoriteCategoryIds: categories.slice(0, 10).map((category) => category.id),
    })
    const { container } = await renderPreferences()

    expect(await screen.findByRole('button', { name: 'Rubro 10' })).toBeDisabled()
    expect(screen.getByText(copy.favorites.limitReached(10))).toBeVisible()
    expect(screen.getByRole('button', { name: 'Rubro 0' })).toBeEnabled()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('goes back to the saved preferences when saving fails', async () => {
    server.use(
      http.put('/api/v1/users/me/preferences', () =>
        HttpResponse.json(
          { errors: [{ code: 'server_error', description: 'x' }] },
          { status: 500 },
        ),
      ),
    )
    const { container } = await renderPreferences()

    await userEvent.click(screen.getByRole('radio', { name: copy.theme.options.DARK }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.saveError)
    await waitFor(() =>
      expect(screen.getByRole('radio', { name: /Como el dispositivo/ })).toBeChecked(),
    )
    expect(root.dataset.theme).toBeUndefined()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('offers a retry when the preferences fail to load', async () => {
    let fail = true
    server.use(
      http.get('/api/v1/users/me/preferences', () =>
        fail
          ? HttpResponse.json(
              { errors: [{ code: 'server_error', description: 'x' }] },
              { status: 500 },
            )
          : HttpResponse.json({ content: mockPreferences, metadata: {} }),
      ),
    )
    signInAs()
    const { container } = renderApp(paths.account)

    expect(await screen.findByText(copy.loadError)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
    fail = false
    await userEvent.click(screen.getByRole('button', { name: copy.retry }))

    expect(await screen.findByRole('group', { name: copy.theme.legend })).toBeVisible()
  })
})

const notifications = () => screen.getByRole('group', { name: pushCopy.legend })

describe('new promotion notifications', () => {
  it('explains that this browser cannot receive them', async () => {
    await renderPreferences()

    expect(within(notifications()).getByText(pushCopy.states.unsupported)).toBeVisible()
    expect(within(notifications()).queryByRole('checkbox')).not.toBeInTheDocument()
  })

  it('asks iPhone members to install the app first', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(
      'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148',
    )
    const { container } = await renderPreferences()

    expect(within(notifications()).getByText(pushCopy.states['install-required'])).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('asks for permission only when turned on, then subscribes this browser', async () => {
    const { requestPermission, pushManager } = stubPushBrowser()
    const subscriptions: unknown[] = []
    server.events.on('request:start', async ({ request }) => {
      if (request.method === 'POST' && request.url.endsWith('/push-subscriptions')) {
        subscriptions.push(await request.clone().json())
      }
    })
    const saves = recordSaves()
    const { container } = await renderPreferences()
    const toggle = await within(notifications()).findByRole('checkbox', { name: pushCopy.label })
    await waitFor(() => expect(toggle).toBeEnabled())
    expect(requestPermission).not.toHaveBeenCalled()

    await userEvent.click(toggle)

    await waitFor(() => expect(toggle).toBeChecked())
    expect(requestPermission).toHaveBeenCalledOnce()
    expect(pushManager.subscribe).toHaveBeenCalledWith({
      userVisibleOnly: true,
      applicationServerKey: expect.any(Uint8Array),
    })
    expect(pushManager.subscribe.mock.calls[0]?.[0].applicationServerKey).toHaveLength(65)
    expect(subscriptions).toEqual([subscriptionJson])
    expect(saves).toEqual([{ ...mockPreferences, notifyNewPromotions: true }])
    expect(screen.getByText(pushCopy.noFavorites)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('turns them off: removes this browser and clears the flag', async () => {
    const { subscription } = stubPushBrowser({ permission: 'granted', subscribed: true })
    servePreferences({ notifyNewPromotions: true, favoriteCategoryIds: ['cat_01'] })
    const deletions: unknown[] = []
    server.events.on('request:start', async ({ request }) => {
      if (request.method === 'DELETE' && request.url.endsWith('/push-subscriptions')) {
        deletions.push(await request.clone().json())
      }
    })
    const saves = recordSaves()
    await renderPreferences()
    const toggle = await within(notifications()).findByRole('checkbox', { name: pushCopy.label })
    await waitFor(() => expect(toggle).toBeChecked())

    await userEvent.click(toggle)

    await waitFor(() => expect(toggle).not.toBeChecked())
    expect(deletions).toEqual([{ endpoint: subscriptionJson.endpoint }])
    expect(subscription.unsubscribe).toHaveBeenCalled()
    expect(saves).toEqual([
      { ...mockPreferences, favoriteCategoryIds: ['cat_01'], notifyNewPromotions: false },
    ])
  })

  it('explains a blocked permission', async () => {
    stubPushBrowser({ permission: 'denied' })
    const { container } = await renderPreferences()

    expect(await within(notifications()).findByText(pushCopy.states.denied)).toBeVisible()
    expect(within(notifications()).getByRole('checkbox')).toBeDisabled()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('stays off when the member closes the permission prompt', async () => {
    const { pushManager } = stubPushBrowser({ answer: 'default' })
    await renderPreferences()
    const toggle = await within(notifications()).findByRole('checkbox', { name: pushCopy.label })
    await waitFor(() => expect(toggle).toBeEnabled())

    await userEvent.click(toggle)

    expect(await screen.findByRole('alert')).toHaveTextContent(pushCopy.problems.not_allowed)
    expect(toggle).not.toBeChecked()
    expect(pushManager.subscribe).not.toHaveBeenCalled()
  })

  it('says when push is not configured yet', async () => {
    stubPushBrowser()
    server.use(
      http.get('/api/v1/push/public-key', () =>
        HttpResponse.json(
          { errors: [{ code: 'push_unavailable', description: 'x' }] },
          { status: 503 },
        ),
      ),
    )
    const { container } = await renderPreferences()

    expect(await within(notifications()).findByText(pushCopy.states.unavailable)).toBeVisible()
    expect(within(notifications()).getByRole('checkbox')).toBeDisabled()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('reports a failed subscription and stays off', async () => {
    stubPushBrowser()
    server.use(
      http.post('/api/v1/users/me/push-subscriptions', () =>
        HttpResponse.json(
          { errors: [{ code: 'server_error', description: 'x' }] },
          { status: 500 },
        ),
      ),
    )
    await renderPreferences()
    const toggle = await within(notifications()).findByRole('checkbox', { name: pushCopy.label })
    await waitFor(() => expect(toggle).toBeEnabled())

    await userEvent.click(toggle)

    expect(await screen.findByRole('alert')).toHaveTextContent(pushCopy.problems.enable_failed)
    expect(toggle).not.toBeChecked()
  })
})
