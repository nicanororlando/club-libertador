import { readFileSync } from 'node:fs'
import { fileURLToPath, URL } from 'node:url'

import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig, type Plugin } from 'vite'
import { VitePWA } from 'vite-plugin-pwa'

import { pwaOptions } from './pwa.config.ts'

// The MSW worker lives outside public/, so no build ever ships it; only `npm run dev:mock` serves it.
function mockServiceWorker(): Plugin {
  const worker = new URL('./mock-public/mockServiceWorker.js', import.meta.url)
  return {
    name: 'club:mock-service-worker',
    apply: 'serve',
    configureServer(server) {
      server.middlewares.use('/mockServiceWorker.js', (_request, response) => {
        response.setHeader('Content-Type', 'text/javascript')
        response.end(readFileSync(worker))
      })
    },
  }
}

// `vite preview` serves the production build with the same headers as Cloudflare Pages
// (public/_headers), so e2e tests run under the real Content-Security-Policy.
function readGlobalHeaders(): Record<string, string> {
  const lines = readFileSync(new URL('./public/_headers', import.meta.url), 'utf8').split('\n')
  const headers: Record<string, string> = {}
  let inGlobalBlock = false
  for (const line of lines) {
    if (!line.trim() || line.trim().startsWith('#')) continue
    if (!/^\s/.test(line)) {
      inGlobalBlock = line.trim() === '/*'
      continue
    }
    const separator = line.indexOf(':')
    if (inGlobalBlock && separator > 0) {
      headers[line.slice(0, separator).trim()] = line.slice(separator + 1).trim()
    }
  }
  return headers
}

export default defineConfig(({ mode }) => ({
  plugins: [react(), tailwindcss(), VitePWA(pwaOptions), mode === 'mock' && mockServiceWorker()],
  // The commit being built (CI sets GITHUB_SHA); sent with client error reports.
  define: { APP_RELEASE: JSON.stringify(process.env.GITHUB_SHA ?? 'local') },
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  server: {
    port: 5173,
    strictPort: true,
    proxy: { '/api': 'http://localhost:5080' },
  },
  preview: {
    port: 4173,
    strictPort: true,
    headers: readGlobalHeaders(),
  },
}))
