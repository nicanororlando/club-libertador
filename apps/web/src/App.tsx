import { useState } from 'react'
import { RouterProvider } from 'react-router'

import { AppProviders } from '@/app/AppProviders'
import { createAppRouter } from '@/app/router'
import { UpdateToast } from '@/components/layout/UpdateToast'
import type { SessionProviderComponent } from '@/features/session/SessionProvider'
import type { RuntimeConfig } from '@/services/config'

interface AppProps {
  config: RuntimeConfig
  sessionProvider: SessionProviderComponent
}

export default function App({ config, sessionProvider }: AppProps) {
  const [router] = useState(() => createAppRouter(config))
  return (
    <AppProviders config={config} sessionProvider={sessionProvider}>
      <RouterProvider router={router} />
      <UpdateToast />
    </AppProviders>
  )
}
