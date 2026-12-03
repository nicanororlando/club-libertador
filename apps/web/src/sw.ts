import {
  cleanupOutdatedCaches,
  createHandlerBoundToURL,
  precacheAndRoute,
} from 'workbox-precaching'
import type { PrecacheEntry } from 'workbox-precaching'
import { NavigationRoute, registerRoute } from 'workbox-routing'

import { NAVIGATE_FALLBACK, navigateFallbackDenylist } from './serviceWorker/navigation'
import { handleNotificationClick, handlePush } from './serviceWorker/pushHandlers'

// vite-plugin-pwa (injectManifest) replaces __WB_MANIFEST with the precache list of pwa.config.ts.
declare const self: ServiceWorkerGlobalScope & { __WB_MANIFEST: (PrecacheEntry | string)[] }

// registerType 'prompt': a new version waits until the member accepts it (UpdateToast).
self.addEventListener('message', (event) => {
  if ((event.data as { type?: unknown } | null)?.type === 'SKIP_WAITING') {
    event.waitUntil(self.skipWaiting())
  }
})

// The built shell only. No runtime caching: the API and the runtime settings always come from
// the network.
// oxlint-disable-next-line eslint/no-underscore-dangle -- the injection point's fixed name
precacheAndRoute(self.__WB_MANIFEST)
cleanupOutdatedCaches()
registerRoute(
  new NavigationRoute(createHandlerBoundToURL(NAVIGATE_FALLBACK), {
    denylist: [...navigateFallbackDenylist],
  }),
)

self.addEventListener('push', (event) => handlePush(event, self.registration, self.location.origin))
self.addEventListener('notificationclick', (event) =>
  handleNotificationClick(event, self.clients, self.location.origin),
)
