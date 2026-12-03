import '@fontsource-variable/geist'
import '@fontsource-variable/geist-mono'
import './styles/index.css'

import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'

import App from './App'
import { StartupError } from './components/layout/StartupError'
import {
  loadSessionProvider,
  type SessionProviderComponent,
} from './features/session/SessionProvider'
import { loadConfig, type RuntimeConfig } from './services/config'
import { enableRemoteErrorReporting, reportError, startWebVitals } from './services/telemetry'

// The MSW browser worker runs only in `npm run dev:mock` (VITE_USE_MOCKS=true).
async function enableMocking() {
  if (import.meta.env.VITE_USE_MOCKS !== 'true') return
  const { worker } = await import('./mocks/browser')
  await worker.start({ onUnhandledFrame: 'bypass' })
}

async function loadRuntimeConfig(): Promise<RuntimeConfig | undefined> {
  try {
    return await loadConfig()
  } catch (error) {
    reportError(error, { source: 'config' })
    return undefined
  }
}

// Resolved before the first render, so the session (and http.ts's token provider) is in place
// before any page asks for data.
async function resolveSessionProvider(
  config: RuntimeConfig,
): Promise<SessionProviderComponent | undefined> {
  try {
    return await loadSessionProvider(config)
  } catch (error) {
    reportError(error, { source: 'session' })
    return undefined
  }
}

async function bootstrap() {
  await enableMocking()
  const root = document.getElementById('root')
  if (!root) throw new Error('Missing #root element')
  // Sign-in settings and the launch mode come from /config.json, so it loads before the app.
  const config = await loadRuntimeConfig()
  if (config) enableRemoteErrorReporting(config.launchMode === 'LIVE')
  const sessionProvider = config && (await resolveSessionProvider(config))
  createRoot(root).render(
    <StrictMode>
      {config && sessionProvider ? (
        <App config={config} sessionProvider={sessionProvider} />
      ) : (
        <StartupError />
      )}
    </StrictMode>,
  )
  await startWebVitals()
}

bootstrap().catch((error: unknown) => reportError(error, { source: 'bootstrap' }))
