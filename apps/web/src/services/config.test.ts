import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'

import { mockRuntimeConfig } from '@/mocks/handlers'
import { server } from '@/mocks/server'

import { createConfigLoader, identityProviderOf, isSignInConfigured } from './config'

describe('runtime config', () => {
  it('loads /config.json once and reuses it', async () => {
    let requests = 0
    server.use(
      http.get('/config.json', () => {
        requests += 1
        return HttpResponse.json(mockRuntimeConfig)
      }),
    )
    const loadConfig = createConfigLoader()

    const [first, second] = await Promise.all([loadConfig(), loadConfig()])
    const third = await loadConfig()

    expect(first).toEqual(mockRuntimeConfig)
    expect(second).toBe(first)
    expect(third).toBe(first)
    expect(requests).toBe(1)
  })

  it('rejects a malformed config and retries on the next call', async () => {
    server.use(
      http.get('/config.json', () => HttpResponse.json({ environment: 3 }), { once: true }),
    )
    const loadConfig = createConfigLoader()

    await expect(loadConfig()).rejects.toThrow('Invalid runtime config')
    await expect(loadConfig()).resolves.toEqual(mockRuntimeConfig)
  })

  it('rejects an unknown launch mode', async () => {
    server.use(
      http.get('/config.json', () =>
        HttpResponse.json({ ...mockRuntimeConfig, launchMode: 'SOON' }),
      ),
    )

    await expect(createConfigLoader()()).rejects.toThrow('Invalid runtime config')
  })

  it('defaults the identity provider to Auth0 and accepts the local one', async () => {
    server.use(
      http.get('/config.json', () => HttpResponse.json(mockRuntimeConfig), { once: true }),
      http.get('/config.json', () =>
        HttpResponse.json({ ...mockRuntimeConfig, identityProvider: 'local' }),
      ),
    )

    expect(identityProviderOf(await createConfigLoader()())).toBe('auth0')
    expect(identityProviderOf(await createConfigLoader()())).toBe('local')
  })

  it('rejects an unknown identity provider', async () => {
    server.use(
      http.get('/config.json', () =>
        HttpResponse.json({ ...mockRuntimeConfig, identityProvider: 'okta' }),
      ),
    )

    await expect(createConfigLoader()()).rejects.toThrow('Invalid runtime config')
  })

  it('reports sign-in as configured with the local identity provider', () => {
    expect(isSignInConfigured({ ...mockRuntimeConfig, identityProvider: 'local' })).toBe(true)
  })

  it('reports sign-in as configured only when the Auth0 settings are present', () => {
    expect(isSignInConfigured(mockRuntimeConfig)).toBe(false)
    expect(
      isSignInConfigured({
        ...mockRuntimeConfig,
        auth0Domain: 'auth.example.com',
        auth0ClientId: 'client',
        auth0Audience: 'https://example.com/api',
      }),
    ).toBe(true)
  })
})
