import type { ComponentType, ReactNode } from 'react'

import { identityProviderOf, isSignInConfigured, type RuntimeConfig } from '@/services/config'

import { AnonymousSessionProvider } from './AnonymousSessionProvider'

export type SessionProviderComponent = ComponentType<{
  config: RuntimeConfig
  children: ReactNode
}>

// Pre-launch mode and environments without an identity provider run without sign-in.
export function usesSignIn(config: RuntimeConfig): boolean {
  return config.launchMode === 'LIVE' && isSignInConfigured(config)
}

// Each identity provider is its own chunk, loaded before the first render only where sign-in runs:
// the Auth0 SDK, or the API's local identity provider (DEC-010, Development only).
export async function loadSessionProvider(
  config: RuntimeConfig,
): Promise<SessionProviderComponent> {
  if (!usesSignIn(config)) return AnonymousSessionProvider
  if (identityProviderOf(config) === 'local') {
    const { LocalSessionProvider } = await import('./LocalSessionProvider')
    return LocalSessionProvider
  }
  const { Auth0SessionProvider } = await import('./Auth0SessionProvider')
  return Auth0SessionProvider
}
