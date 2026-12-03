import type { ReactNode } from 'react'
import { vi } from 'vitest'

// Stands in for `@auth0/auth0-react` in unit tests (registered in setup.ts). Tests set
// `auth0Mock.state` before rendering and assert on the recorded calls.
interface Auth0MockState {
  isLoading: boolean
  isAuthenticated: boolean
  error: Error | undefined
}

interface ProviderOptions {
  onRedirectCallback?: (appState?: { returnTo?: string }) => void
  [option: string]: unknown
}

type ProviderProps = ProviderOptions & { children?: ReactNode }

function createMock() {
  return {
    state: { isLoading: false, isAuthenticated: false, error: undefined } as Auth0MockState,
    providerProps: undefined as ProviderOptions | undefined,
    loginWithRedirect: vi.fn<(options?: unknown) => Promise<void>>(() => Promise.resolve()),
    logout: vi.fn<(options?: unknown) => Promise<void>>(() => Promise.resolve()),
    getAccessTokenSilently: vi.fn<(options?: unknown) => Promise<string>>(() =>
      Promise.resolve('test-access-token'),
    ),
  }
}

export const auth0Mock = createMock()

export function resetAuth0Mock(): void {
  Object.assign(auth0Mock, createMock())
}

export function Auth0Provider({ children, ...props }: ProviderProps): ReactNode {
  auth0Mock.providerProps = props
  return children
}

export function useAuth0() {
  return {
    ...auth0Mock.state,
    loginWithRedirect: auth0Mock.loginWithRedirect,
    logout: auth0Mock.logout,
    getAccessTokenSilently: auth0Mock.getAccessTokenSilently,
  }
}
