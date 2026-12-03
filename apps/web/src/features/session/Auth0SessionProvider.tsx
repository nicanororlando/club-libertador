import { Auth0Provider, useAuth0, type AppState } from '@auth0/auth0-react'
import tokenWorkerUrl from '@auth0/auth0-spa-js/dist/auth0-spa-js.worker.production.js?url'
import { useQueryClient } from '@tanstack/react-query'
import { useCallback, useMemo, useState, type ReactNode } from 'react'

import { paths } from '@/data/paths'
import type { RuntimeConfig } from '@/services/config'
import type { UnauthorizedReason } from '@/services/http'
import { reportError } from '@/services/telemetry'

import { HttpSessionBridge } from './HttpSessionBridge'
import { currentPath, safeReturnTo } from './returnTo'
import { SessionContext, type Session, type SignInOptions } from './sessionContext'
import { useSessionNotice } from './useSessionNotice'

interface Auth0SessionProviderProps {
  config: RuntimeConfig
  children: ReactNode
}

// Sign-in with Auth0 (PKCE, refresh-token rotation, tokens kept in memory only).
export function Auth0SessionProvider({ config, children }: Auth0SessionProviderProps) {
  const [returnTo, setReturnTo] = useState<string>()
  const handleRedirect = useCallback((appState?: AppState) => {
    setReturnTo(safeReturnTo(appState?.returnTo))
  }, [])

  return (
    <Auth0Provider
      domain={config.auth0Domain}
      clientId={config.auth0ClientId}
      authorizationParams={{
        audience: config.auth0Audience,
        redirect_uri: `${window.location.origin}${paths.callback}`,
        ui_locales: 'es',
      }}
      cacheLocation="memory"
      useRefreshTokens
      useRefreshTokensFallback
      // A same-origin worker keeps the CSP free of `worker-src blob:`.
      workerUrl={tokenWorkerUrl}
      onRedirectCallback={handleRedirect}
      skipRedirectCallback={window.location.pathname !== paths.callback}
    >
      <Auth0Session returnTo={returnTo}>{children}</Auth0Session>
    </Auth0Provider>
  )
}

function authorizationParams({ forceLogin, connection }: SignInOptions) {
  if (!forceLogin && !connection) return undefined
  const params: { prompt?: 'login'; connection?: string } = {}
  if (forceLogin) params.prompt = 'login'
  if (connection) params.connection = connection
  return params
}

function Auth0Session({ returnTo, children }: { returnTo?: string; children: ReactNode }) {
  const { isLoading, isAuthenticated, error, loginWithRedirect, logout, getAccessTokenSilently } =
    useAuth0()
  const queryClient = useQueryClient()
  const { notice, showNotice, dismissNotice } = useSessionNotice()

  const signIn = useCallback(
    async (target: string = currentPath(), options: SignInOptions = {}) => {
      try {
        await loginWithRedirect({
          appState: { returnTo: safeReturnTo(target) },
          authorizationParams: authorizationParams(options),
        })
      } catch (signInError) {
        reportError(signInError, { source: 'sign-in' })
        showNotice('signInFailed')
      }
    },
    [loginWithRedirect, showNotice],
  )

  const signOut = useCallback(
    async (target: string = paths.home) => {
      queryClient.clear()
      await logout({
        logoutParams: { returnTo: `${window.location.origin}${safeReturnTo(target)}` },
      })
    },
    [logout, queryClient],
  )

  const getAccessToken = useCallback(async () => {
    const token = await getAccessTokenSilently()
    if (!token) throw new Error('Auth0 returned no access token')
    return token
  }, [getAccessTokenSilently])

  const refreshSession = useCallback(async () => {
    await getAccessTokenSilently({ cacheMode: 'off' })
  }, [getAccessTokenSilently])

  const signInAgain = useCallback(
    async (reason: UnauthorizedReason) => {
      if (reason === 'account_deleted') {
        await signOut(paths.accountDeleted)
        return
      }
      queryClient.clear()
      await signIn(currentPath(), { forceLogin: reason === 'mfa_required' })
    },
    [queryClient, signIn, signOut],
  )

  const session = useMemo<Session>(
    () => ({
      status: isLoading ? 'loading' : isAuthenticated ? 'authenticated' : 'anonymous',
      signInAvailable: true,
      error,
      returnTo,
      notice,
      dismissNotice,
      signIn,
      signOut,
      refreshSession,
    }),
    [
      isLoading,
      isAuthenticated,
      error,
      returnTo,
      notice,
      dismissNotice,
      signIn,
      signOut,
      refreshSession,
    ],
  )

  return (
    <SessionContext value={session}>
      {/* Before the children, so its effects run before any page asks for data. */}
      <HttpSessionBridge getAccessToken={getAccessToken} onRejected={signInAgain} />
      {children}
    </SessionContext>
  )
}
