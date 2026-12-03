import { useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'

import { paths, signInPath } from '@/data/paths'
import { browserLocation } from '@/lib/browserLocation'
import type { DevAuthTokenResponse } from '@/services/api-types'
import type { RuntimeConfig } from '@/services/config'
import { devSignIn, devSignOut, devSignUp, restoreDevSession } from '@/services/devAuth'
import { ApiError, type UnauthorizedReason } from '@/services/http'
import { reportError } from '@/services/telemetry'

import { HttpSessionBridge } from './HttpSessionBridge'
import { LocalSignInContext, type LocalSignIn } from './localSignIn'
import { LocalTokenKeeper } from './localTokens'
import { currentPath, safeReturnTo } from './returnTo'
import { SessionContext, type Session, type SessionStatus } from './sessionContext'
import { useSessionNotice } from './useSessionNotice'

interface LocalSessionProviderProps {
  config: RuntimeConfig
  children: ReactNode
}

function isNoSession(error: unknown): boolean {
  return error instanceof ApiError && error.status === 401
}

async function endSession(keeper: LocalTokenKeeper) {
  keeper.clear()
  try {
    await devSignOut()
  } catch (error) {
    reportError(error, { source: 'sign-out' })
  }
}

// Sign-in with the API's local identity provider (DEC-010, Development only): the session is an
// HttpOnly cookie, the access token stays in memory and is renewed before it expires.
export function LocalSessionProvider({ children }: LocalSessionProviderProps) {
  const queryClient = useQueryClient()
  const { notice, dismissNotice } = useSessionNotice()
  const [keeper] = useState(() => new LocalTokenKeeper(() => restoreDevSession()))
  const [status, setStatus] = useState<SessionStatus>('loading')
  const recoveredToken = useRef<string>(undefined)
  // Set once a rejected session ended: queries still mounted until the page leaves may be rejected
  // again, which must not sign out twice.
  const ended = useRef(false)

  useRestoredSession(keeper, setStatus)

  const forgetWithoutSession = useCallback(
    (error: unknown) => {
      if (!isNoSession(error)) return
      keeper.clear()
      setStatus('anonymous')
    },
    [keeper],
  )

  const getAccessToken = useCallback(async () => {
    try {
      return await keeper.get()
    } catch (error) {
      forgetWithoutSession(error)
      throw error
    }
  }, [keeper, forgetWithoutSession])

  const renew = useCallback(async () => {
    try {
      return await keeper.renew()
    } catch (error) {
      forgetWithoutSession(error)
      throw error
    }
  }, [keeper, forgetWithoutSession])

  useRenewalTimer(keeper, status, renew)

  const signIn = useCallback((target: string = currentPath()) => {
    if (window.location.pathname !== paths.signIn) {
      browserLocation.assign(signInPath(safeReturnTo(target)))
    }
    return Promise.resolve()
  }, [])

  const signOut = useCallback(
    async (target: string = paths.home) => {
      queryClient.clear()
      await endSession(keeper)
      browserLocation.assign(safeReturnTo(target))
    },
    [keeper, queryClient],
  )

  // A rejected token is renewed once and the queries retried; a renewed token that is rejected
  // again (or no session) ends the session and goes to sign in. A deleted account just signs out.
  const recover = useCallback(
    async (reason: UnauthorizedReason) => {
      if (reason === 'account_deleted') {
        await signOut(paths.accountDeleted)
        return
      }
      const rejected = keeper.current
      if (rejected && rejected !== recoveredToken.current) {
        try {
          recoveredToken.current = await renew()
          // Not awaited: the retried queries may be rejected again, which calls this handler anew.
          // invalidateQueries never rejects (its refetch errors stay in the queries).
          void queryClient.invalidateQueries()
          return
        } catch (error) {
          if (!isNoSession(error)) reportError(error, { source: 'session' })
        }
      }
      if (ended.current) return
      ended.current = true
      queryClient.clear()
      await endSession(keeper)
      await signIn(currentPath())
    },
    [keeper, queryClient, renew, signIn, signOut],
  )

  const accept = useCallback(
    (token: DevAuthTokenResponse) => {
      queryClient.clear()
      keeper.set(token)
      recoveredToken.current = undefined
      ended.current = false
      setStatus('authenticated')
    },
    [keeper, queryClient],
  )

  const localSignIn = useMemo<LocalSignIn>(
    () => ({
      signIn: async (credentials) => accept(await devSignIn(credentials)),
      signUp: async (details) => accept(await devSignUp(details)),
    }),
    [accept],
  )

  const refreshSession = useCallback(async () => {
    await renew()
  }, [renew])

  const session = useMemo<Session>(
    () => ({
      status,
      signInAvailable: true,
      error: undefined,
      returnTo: undefined,
      notice,
      dismissNotice,
      signIn,
      signOut,
      refreshSession,
    }),
    [status, notice, dismissNotice, signIn, signOut, refreshSession],
  )

  return (
    <SessionContext value={session}>
      <LocalSignInContext value={localSignIn}>
        <HttpSessionBridge getAccessToken={getAccessToken} onRejected={recover} />
        {children}
      </LocalSignInContext>
    </SessionContext>
  )
}

// Restores the session from its cookie once, on start.
function useRestoredSession(keeper: LocalTokenKeeper, setStatus: (status: SessionStatus) => void) {
  useEffect(() => {
    const controller = new AbortController()
    const restore = async () => {
      try {
        keeper.set(await restoreDevSession(controller.signal))
        setStatus('authenticated')
      } catch (error) {
        if (controller.signal.aborted) return
        if (!isNoSession(error)) reportError(error, { source: 'session' })
        setStatus('anonymous')
      }
    }
    void restore()
    return () => controller.abort()
  }, [keeper, setStatus])
}

// Renews the token a minute before it expires while the member is signed in. A failed renewal
// isn't retried here: the next API call renews it, or signs in again.
function useRenewalTimer(
  keeper: LocalTokenKeeper,
  status: SessionStatus,
  renew: () => Promise<string>,
) {
  useEffect(() => {
    if (status !== 'authenticated') return
    let timer: number | undefined
    const schedule = () => {
      const wait = keeper.msUntilRenewal()
      if (wait !== undefined) timer = window.setTimeout(() => void renewAndSchedule(), wait)
    }
    const renewAndSchedule = async () => {
      try {
        await renew()
        schedule()
      } catch (error) {
        if (!isNoSession(error)) reportError(error, { source: 'session' })
      }
    }
    schedule()
    return () => window.clearTimeout(timer)
  }, [keeper, status, renew])
}
