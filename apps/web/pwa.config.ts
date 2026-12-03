import type { VitePWAOptions } from 'vite-plugin-pwa'

import { tokens } from './src/styles/tokens.ts'

// The service worker is our own (src/sw.ts, spec 20: push notifications) with the precache list
// injected at build time. It precaches the built shell only. API responses and the runtime
// settings in /config.json must always come from the network, so they are never precached and
// the service worker has no runtime caching (pwa.test.ts checks src/sw.ts).
export const pwaOptions: Partial<VitePWAOptions> = {
  strategies: 'injectManifest',
  srcDir: 'src',
  filename: 'sw.ts',
  registerType: 'prompt',
  injectRegister: false,
  includeAssets: ['favicon.ico', 'favicon.svg', 'apple-touch-icon-180x180.png'],
  manifest: {
    name: 'Club Libertador',
    short_name: 'Club',
    description: 'Descuentos de los comercios de Libertador San Martín para los socios del club.',
    lang: 'es-AR',
    start_url: '/',
    scope: '/',
    display: 'standalone',
    background_color: tokens.colors.surface,
    theme_color: tokens.colors.primary,
    icons: [
      { src: '/pwa-192x192.png', sizes: '192x192', type: 'image/png', purpose: 'any' },
      { src: '/pwa-512x512.png', sizes: '512x512', type: 'image/png', purpose: 'any' },
      {
        src: '/maskable-icon-192x192.png',
        sizes: '192x192',
        type: 'image/png',
        purpose: 'maskable',
      },
      {
        src: '/maskable-icon-512x512.png',
        sizes: '512x512',
        type: 'image/png',
        purpose: 'maskable',
      },
    ],
  },
  // Navigation fallback and outdated-cache cleanup live in src/sw.ts (serviceWorker/navigation.ts).
  injectManifest: {
    globPatterns: ['**/*.{js,css,html,svg,png,ico}'],
    // The Open Graph image is for link previews only, never needed offline.
    globIgnores: ['**/mockServiceWorker.js', '**/config.json', '**/og-image.png'],
  },
}
