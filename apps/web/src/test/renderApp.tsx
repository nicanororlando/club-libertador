import { render } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { createMemoryRouter, RouterProvider, type RouteObject } from 'react-router'
import { beforeAll } from 'vitest'

import { AppProviders } from '@/app/AppProviders'
import { createQueryClient } from '@/app/queryClient'
import {
  buildRoutes,
  localPageRoutes,
  pageRoutes,
  pageRoutesFor,
  type RouteHandle,
} from '@/app/router'
import { loadMemberWelcome } from '@/components/sections/member/loadMemberWelcome'
import { AnonymousSessionProvider } from '@/features/session/AnonymousSessionProvider'
import { Auth0SessionProvider } from '@/features/session/Auth0SessionProvider'
import { LocalSessionProvider } from '@/features/session/LocalSessionProvider'
import { usesSignIn, type SessionProviderComponent } from '@/features/session/SessionProvider'
import { mockDevToken, mockMe } from '@/mocks/data'
import { mockRuntimeConfig } from '@/mocks/handlers'
import { server } from '@/mocks/server'
import type { MeResponse } from '@/services/api-types'
import { identityProviderOf, type RuntimeConfig } from '@/services/config'

import { auth0Mock } from './auth0Mock'

function pageLoaders(routes: RouteObject[]): RouteHandle['load'][] {
  return routes.flatMap((route) => {
    const handle = route.handle as RouteHandle | undefined
    return [...(handle ? [handle.load] : []), ...pageLoaders(route.children ?? [])]
  })
}

// Every page is a lazy chunk whose first import (transform and evaluation) can take seconds while
// the whole suite runs in parallel. Importing them once per test file, before its tests, keeps that
// cost out of the tests' find timeouts (setup.ts), which then only measure the app. The member
// welcome, a lazy chunk inside the home page, too.
const PRELOAD_TIMEOUT_MS = 60_000
beforeAll(async () => {
  await Promise.all(
    [...pageLoaders([...localPageRoutes, ...pageRoutes]), loadMemberWelcome].map((load) => load()),
  )
}, PRELOAD_TIMEOUT_MS)

// An environment with an Auth0 tenant configured (the Auth0 SDK is mocked in unit tests).
export const signInConfig: RuntimeConfig = {
  ...mockRuntimeConfig,
  auth0Domain: 'auth.example.test',
  auth0ClientId: 'web-client',
  auth0Audience: 'https://example.test/api',
}

export const prelaunchConfig: RuntimeConfig = { ...mockRuntimeConfig, launchMode: 'PRELAUNCH' }

// The local development environment, with the API's local identity provider (DEC-010).
export const localConfig: RuntimeConfig = { ...mockRuntimeConfig, identityProvider: 'local' }

// The provider loadSessionProvider resolves for the config, picked synchronously for rendering.
export function sessionProviderFor(config: RuntimeConfig): SessionProviderComponent {
  if (!usesSignIn(config)) return AnonymousSessionProvider
  return identityProviderOf(config) === 'local' ? LocalSessionProvider : Auth0SessionProvider
}

interface RenderAppOptions {
  config?: RuntimeConfig
  pages?: RouteObject[]
  // Renders in React strict mode, which runs every effect twice on mount (as main.tsx does).
  strictMode?: boolean
}

export function renderApp(
  path = '/',
  { config = signInConfig, pages, strictMode = false }: RenderAppOptions = {},
) {
  const router = createMemoryRouter(buildRoutes(pages ?? pageRoutesFor(config)), {
    initialEntries: [path],
  })
  const result = render(
    <AppProviders
      config={config}
      sessionProvider={sessionProviderFor(config)}
      queryClient={createQueryClient({ retryDelay: 0 })}
    >
      <RouterProvider router={router} />
    </AppProviders>,
    { reactStrictMode: strictMode },
  )
  return { router, ...result }
}

// Signs the visitor in (mocked Auth0) as the given member.
export function signInAs(overrides: Partial<MeResponse> = {}): MeResponse {
  const me = { ...mockMe, ...overrides }
  auth0Mock.state = { isLoading: false, isAuthenticated: true, error: undefined }
  server.use(http.get('/api/v1/users/me', () => HttpResponse.json({ content: me, metadata: {} })))
  return me
}

// Starts with a local session (the session cookie is valid) for the given member.
export function signInLocallyAs(overrides: Partial<MeResponse> = {}): MeResponse {
  const me = { ...mockMe, ...overrides }
  server.use(
    http.post('/api/dev-auth/session', () =>
      HttpResponse.json({ content: mockDevToken, metadata: {} }),
    ),
    http.get('/api/v1/users/me', () => HttpResponse.json({ content: me, metadata: {} })),
  )
  return me
}

// Records every request the app makes (MSW), for example to check that none goes to /api.
export function recordRequests(): string[] {
  const urls: string[] = []
  server.events.on('request:start', ({ request }) => {
    urls.push(new URL(request.url).pathname)
  })
  return urls
}
