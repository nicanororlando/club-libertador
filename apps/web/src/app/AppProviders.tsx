import { QueryClientProvider, type QueryClient } from '@tanstack/react-query'
import { useState, type ReactNode } from 'react'

import { PreferencesSync } from '@/features/preferences/PreferencesSync'
import type { SessionProviderComponent } from '@/features/session/SessionProvider'
import type { RuntimeConfig } from '@/services/config'

import { createQueryClient } from './queryClient'
import { RuntimeConfigContext } from './runtimeConfig'

interface AppProvidersProps {
  config: RuntimeConfig
  // Resolved by loadSessionProvider before the first render.
  sessionProvider: SessionProviderComponent
  // Tests pass a client without retry backoff; the app creates its own.
  queryClient?: QueryClient
  children: ReactNode
}

export function AppProviders({
  config,
  sessionProvider: SessionProvider,
  queryClient: providedClient,
  children,
}: AppProvidersProps) {
  const [queryClient] = useState(() => providedClient ?? createQueryClient())
  return (
    <RuntimeConfigContext value={config}>
      <QueryClientProvider client={queryClient}>
        <SessionProvider config={config}>
          <PreferencesSync />
          {children}
        </SessionProvider>
      </QueryClientProvider>
    </RuntimeConfigContext>
  )
}
