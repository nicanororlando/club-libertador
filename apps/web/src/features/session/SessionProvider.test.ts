import { describe, expect, it } from 'vitest'

import { localConfig, signInConfig } from '@/test/renderApp'

import { AnonymousSessionProvider } from './AnonymousSessionProvider'
import { Auth0SessionProvider } from './Auth0SessionProvider'
import { LocalSessionProvider } from './LocalSessionProvider'
import { loadSessionProvider } from './SessionProvider'

describe('loadSessionProvider', () => {
  it('loads the Auth0 provider in LIVE mode with sign-in configured', async () => {
    expect(await loadSessionProvider(signInConfig)).toBe(Auth0SessionProvider)
  })

  it('loads the local provider when the config asks for the local identity provider', async () => {
    expect(await loadSessionProvider(localConfig)).toBe(LocalSessionProvider)
  })

  it('uses the anonymous provider in pre-launch mode, even with sign-in configured', async () => {
    expect(await loadSessionProvider({ ...signInConfig, launchMode: 'PRELAUNCH' })).toBe(
      AnonymousSessionProvider,
    )
  })

  it('uses the anonymous provider when the environment has no Auth0 tenant', async () => {
    expect(await loadSessionProvider({ ...signInConfig, auth0ClientId: '' })).toBe(
      AnonymousSessionProvider,
    )
  })
})
