import { describe, expect, it, vi } from 'vitest'

import { pushCopy } from '@/data/es-AR/notifications'

import {
  handleNotificationClick,
  handlePush,
  parsePushPayload,
  type ClientsLike,
  type NotifierLike,
} from './pushHandlers'

const origin = 'https://clublibertador.com'

function pushEvent(message: unknown) {
  const waits: Promise<unknown>[] = []
  return {
    waits,
    event: {
      data:
        message === undefined
          ? null
          : {
              json: () => {
                if (typeof message === 'string') return JSON.parse(message) as unknown
                return message
              },
            },
      waitUntil: (promise: Promise<unknown>) => waits.push(promise),
    },
  }
}

function clickEvent(data: unknown) {
  const waits: Promise<unknown>[] = []
  const close = vi.fn<() => void>()
  return {
    waits,
    close,
    event: { notification: { data, close }, waitUntil: (p: Promise<unknown>) => waits.push(p) },
  }
}

function fakeClients(urls: string[]) {
  const windows = urls.map((url) => ({
    url,
    focus: vi.fn<() => Promise<unknown>>(() => Promise.resolve()),
  }))
  const clients: ClientsLike = {
    matchAll: vi.fn<ClientsLike['matchAll']>(() => Promise.resolve(windows)),
    openWindow: vi.fn<ClientsLike['openWindow']>(() => Promise.resolve(null)),
  }
  return { clients, windows }
}

describe('push messages', () => {
  it('shows the promotion notification and keeps the worker alive until it shows', async () => {
    const showNotification = vi.fn<NotifierLike['showNotification']>(() => Promise.resolve())
    const { event, waits } = pushEvent({
      title: 'La Panadería publicó una promoción',
      body: '2x1 en medialunas',
      url: '/promociones/pro_01',
    })

    handlePush(event, { showNotification }, origin)
    await Promise.all(waits)

    expect(waits).toHaveLength(1)
    expect(showNotification).toHaveBeenCalledWith('La Panadería publicó una promoción', {
      body: '2x1 en medialunas',
      icon: '/pwa-192x192.png',
      lang: 'es-AR',
      tag: '/promociones/pro_01',
      data: { url: '/promociones/pro_01' },
    })
  })

  it.each([
    ['no data', undefined],
    ['invalid JSON', '{nope'],
    ['a list', [1, 2]],
    ['blank fields', { title: ' ', body: 7, url: null }],
  ])('still shows a notification for a message with %s', (_case, message) => {
    expect(parsePushPayload(pushEvent(message).event.data, origin)).toEqual({
      title: pushCopy.fallbackTitle,
      body: pushCopy.fallbackBody,
      url: '/',
    })
  })

  it.each([
    'https://evil.example/x',
    '//evil.example/x',
    '/\\evil.example',
    '/\t/evil.example',
    'javascript:alert(1)',
    'data:text/html,x',
  ])('never links outside the app (%j)', (url) => {
    const { data } = pushEvent({ title: 'T', body: 'B', url }).event

    expect(parsePushPayload(data, origin).url).toBe('/')
  })

  it('trims and bounds the texts', () => {
    const payload = parsePushPayload(
      pushEvent({ title: `  ${'a'.repeat(300)}`, body: ' Hola ', url: '/' }).event.data,
      origin,
    )

    expect(payload.title).toHaveLength(200)
    expect(payload.body).toBe('Hola')
  })
})

describe('notification clicks', () => {
  it('focuses the window already showing the page', async () => {
    const { clients, windows } = fakeClients([`${origin}/`, `${origin}/promociones/pro_01`])
    const { event, waits, close } = clickEvent({ url: '/promociones/pro_01' })

    handleNotificationClick(event, clients, origin)
    await Promise.all(waits)

    expect(close).toHaveBeenCalled()
    expect(windows[1]?.focus).toHaveBeenCalled()
    expect(windows[0]?.focus).not.toHaveBeenCalled()
    expect(clients.openWindow).not.toHaveBeenCalled()
  })

  it('opens the page when no window shows it', async () => {
    const { clients } = fakeClients([`${origin}/cuenta`])
    const { event, waits } = clickEvent({ url: '/promociones/pro_02' })

    handleNotificationClick(event, clients, origin)
    await Promise.all(waits)

    expect(clients.openWindow).toHaveBeenCalledWith(`${origin}/promociones/pro_02`)
  })

  it.each(['https://evil.example', '/\t/evil.example', '/\\evil.example'])(
    'opens the home page for a notification without a valid link (%j)',
    async (url) => {
      const { clients } = fakeClients([])
      const { event, waits } = clickEvent({ url })

      handleNotificationClick(event, clients, origin)
      await Promise.all(waits)

      expect(clients.openWindow).toHaveBeenCalledWith(`${origin}/`)
    },
  )
})
