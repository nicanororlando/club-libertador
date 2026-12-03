// The service worker's push handling (spec 20), written against the few event and client members
// it uses so unit tests can drive it; src/sw.ts wires it to the real events. Relative imports only:
// the service worker is bundled on its own.
import { pushCopy } from '../data/es-AR/notifications'
import { sameOriginPath } from '../lib/sameOrigin'

export interface PushPayload {
  title: string
  body: string
  // An app path, for example /promociones/{id}.
  url: string
}

interface ExtendableEventLike {
  waitUntil(promise: Promise<unknown>): void
}

export interface PushEventLike extends ExtendableEventLike {
  readonly data: { json(): unknown } | null
}

export interface NotificationClickEventLike extends ExtendableEventLike {
  readonly notification: { readonly data: unknown; close(): void }
}

export interface NotifierLike {
  showNotification(title: string, options?: NotificationOptions): Promise<void>
}

interface WindowClientLike {
  readonly url: string
  focus(): Promise<unknown>
}

export interface ClientsLike {
  matchAll(options: {
    type: 'window'
    includeUncontrolled: boolean
  }): Promise<readonly WindowClientLike[]>
  openWindow(url: string): Promise<unknown>
}

const ICON = '/pwa-192x192.png'
const TEXT_MAX = 200

// Only paths of this app: a message can never send the member to another site.
function appPath(value: unknown, origin: string): string {
  return sameOriginPath(value, origin) ?? '/'
}

function text(value: unknown, fallback: string): string {
  return typeof value === 'string' && value.trim() ? value.trim().slice(0, TEXT_MAX) : fallback
}

function readJson(data: PushEventLike['data']): Record<string, unknown> {
  try {
    const value = data?.json()
    return typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : {}
  } catch {
    return {}
  }
}

// Browsers require a visible notification for every push, so a damaged message still shows one.
export function parsePushPayload(data: PushEventLike['data'], origin: string): PushPayload {
  const message = readJson(data)
  return {
    title: text(message.title, pushCopy.fallbackTitle),
    body: text(message.body, pushCopy.fallbackBody),
    url: appPath(message.url, origin),
  }
}

export function notificationOptions({ body, url }: PushPayload): NotificationOptions {
  return { body, icon: ICON, lang: 'es-AR', tag: url, data: { url } }
}

export function handlePush(event: PushEventLike, notifier: NotifierLike, origin: string) {
  const payload = parsePushPayload(event.data, origin)
  event.waitUntil(notifier.showNotification(payload.title, notificationOptions(payload)))
}

async function focusOrOpen(clients: ClientsLike, url: string) {
  const windows = await clients.matchAll({ type: 'window', includeUncontrolled: true })
  const open = windows.find((client) => client.url === url)
  if (open) await open.focus()
  else await clients.openWindow(url)
}

// Focuses the app window already showing the notification's page, or opens it.
export function handleNotificationClick(
  event: NotificationClickEventLike,
  clients: ClientsLike,
  origin: string,
) {
  event.notification.close()
  const data = event.notification.data as { url?: unknown } | null
  event.waitUntil(focusOrOpen(clients, new URL(appPath(data?.url, origin), origin).href))
}
