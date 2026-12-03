import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

import { describe, expect, it } from 'vitest'

import { pwaOptions } from '../../pwa.config.ts'
import { NAVIGATE_FALLBACK, usesAppShell } from '../serviceWorker/navigation'

const injectManifest = pwaOptions.injectManifest ?? {}
const serviceWorker = readFileSync(
  join(dirname(fileURLToPath(import.meta.url)), '../sw.ts'),
  'utf8',
)

describe('service worker configuration', () => {
  it('asks before activating a new version', () => {
    expect(pwaOptions.registerType).toBe('prompt')
    expect(serviceWorker).toContain("'SKIP_WAITING'")
    // Only on the update prompt's message, never on install.
    expect(serviceWorker.match(/skipWaiting\(/g)).toHaveLength(1)
    expect(serviceWorker).not.toContain('clientsClaim')
  })

  it('builds our own service worker with the injected precache list', () => {
    expect(pwaOptions).toMatchObject({
      strategies: 'injectManifest',
      srcDir: 'src',
      filename: 'sw.ts',
    })
    expect(serviceWorker).toContain('precacheAndRoute(self.__WB_MANIFEST)')
    expect(serviceWorker).toContain('cleanupOutdatedCaches()')
  })

  it('never serves the app shell for API or redirect routes', () => {
    expect(NAVIGATE_FALLBACK).toBe('/index.html')
    expect(usesAppShell('/api/planes')).toBe(false)
    expect(usesAppShell('/r/abc123')).toBe(false)
    expect(usesAppShell('/promociones')).toBe(true)
  })

  it('never caches API responses or the runtime config', () => {
    // Runtime caching would need a workbox strategy; the service worker registers only the
    // precache and the navigation fallback.
    expect(serviceWorker).not.toMatch(/workbox-strategies|workbox-recipes|runtimeCaching/)
    expect(serviceWorker.match(/registerRoute\(/g)).toHaveLength(1)
    expect(injectManifest.globIgnores).toEqual(
      expect.arrayContaining(['**/config.json', '**/mockServiceWorker.js']),
    )
    expect(injectManifest.globPatterns?.some((pattern) => pattern.includes('json'))).toBe(false)
  })

  it('handles push messages and notification clicks', () => {
    expect(serviceWorker).toMatch(/addEventListener\('push'/)
    expect(serviceWorker).toMatch(/addEventListener\('notificationclick'/)
  })
})
