import { fetchJson } from './http'

// Runtime settings, written per environment at deploy time; the build itself is the same everywhere.
// PRELAUNCH exposes only the landing and static pages and never calls /api (spec 08).
export type LaunchMode = 'PRELAUNCH' | 'LIVE'

// Who signs members in: Auth0 (every deployed environment) or the API's local identity provider
// (DEC-010, Development only). A missing value means Auth0.
export type IdentityProvider = 'auth0' | 'local'

export interface RuntimeConfig {
  auth0Domain: string
  auth0ClientId: string
  auth0Audience: string
  environment: string
  launchMode: LaunchMode
  identityProvider?: IdentityProvider
}

const configKeys = ['auth0Domain', 'auth0ClientId', 'auth0Audience', 'environment'] as const
const launchModes: readonly unknown[] = ['PRELAUNCH', 'LIVE'] satisfies LaunchMode[]
const identityProviders: readonly unknown[] = [undefined, 'auth0', 'local'] satisfies (
  IdentityProvider | undefined
)[]

function isRuntimeConfig(value: unknown): value is RuntimeConfig {
  if (typeof value !== 'object' || value === null) return false
  const record = value as Record<string, unknown>
  return (
    configKeys.every((key) => typeof record[key] === 'string') &&
    launchModes.includes(record.launchMode) &&
    identityProviders.includes(record.identityProvider)
  )
}

export function identityProviderOf(config: RuntimeConfig): IdentityProvider {
  return config.identityProvider ?? 'auth0'
}

// Sign-in works with the local identity provider, or once the environment has an Auth0 tenant.
export function isSignInConfigured(config: RuntimeConfig): boolean {
  if (identityProviderOf(config) === 'local') return true
  return config.auth0Domain !== '' && config.auth0ClientId !== '' && config.auth0Audience !== ''
}

async function fetchRuntimeConfig(): Promise<RuntimeConfig> {
  const value = await fetchJson<unknown>('/config.json')
  if (!isRuntimeConfig(value)) throw new Error('Invalid runtime config in /config.json')
  return value
}

// Loads /config.json once; a failed load is retried on the next call.
export function createConfigLoader(): () => Promise<RuntimeConfig> {
  let pending: Promise<RuntimeConfig> | undefined
  return async () => {
    pending ??= fetchRuntimeConfig()
    try {
      return await pending
    } catch (error) {
      pending = undefined
      throw error
    }
  }
}

export const loadConfig = createConfigLoader()
