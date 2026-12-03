import { useQuery } from '@tanstack/react-query'

import { clock } from '@/lib/clock'
import type { CredentialResponse } from '@/services/api-types'
import { credentialKeys, issueCredential } from '@/services/credential'
import { ApiError } from '@/services/http'

// While a request fails, try again every 10 s (the API allows 12 credentials a minute).
export const CREDENTIAL_RETRY_MS = 10_000
// Coming back to the page within 10 s of the last credential keeps it (it is valid for 45 s).
export const CREDENTIAL_FRESH_MS = 10_000

export interface LiveCredentialData extends CredentialResponse {
  // When it arrived (clock.now()): the next one is due refreshAfterSeconds later.
  receivedAt: number
}

export type LiveCredential =
  | { kind: 'loading' }
  | {
      kind: 'ready'
      credential: LiveCredentialData
      // Seconds until the next credential.
      refreshIn: number
      // The last renewal failed or waits for the network; the credential is still valid.
      reconnecting: boolean
    }
  | { kind: 'notEntitled' }
  | { kind: 'unverified' }
  | { kind: 'offline' }
  | { kind: 'error'; rateLimited: boolean; retry: () => void }

function forbiddenCode(error: unknown): string | undefined {
  return error instanceof ApiError && error.status === 403 ? error.code : undefined
}

async function fetchCredential(signal: AbortSignal): Promise<LiveCredentialData> {
  const credential = await issueCredential(signal)
  return { ...credential, receivedAt: clock.now() }
}

function failure(error: unknown, retry: () => void): LiveCredential {
  const forbidden = forbiddenCode(error)
  if (forbidden === 'email_not_verified') return { kind: 'unverified' }
  if (forbidden) return { kind: 'notEntitled' }
  const offline = !navigator.onLine || (error instanceof ApiError && error.code === 'network_error')
  if (offline) return { kind: 'offline' }
  const rateLimited = error instanceof ApiError && error.status === 429
  return { kind: 'error', rateLimited, retry }
}

// The member's live credential: renewed every refreshAfterSeconds while the page is visible, when
// it becomes visible again and when the network comes back. A failed renewal keeps the last
// credential on screen until it expires. `now` is the page's ticking clock (useNow).
export function useLiveCredential(now: number): LiveCredential {
  const query = useQuery({
    queryKey: credentialKeys.current,
    queryFn: ({ signal }) => fetchCredential(signal),
    staleTime: CREDENTIAL_FRESH_MS,
    // A credential is never shown again after leaving the page.
    gcTime: 0,
    refetchInterval: ({ state }) => {
      if (forbiddenCode(state.error)) return false
      if (state.status === 'error') return CREDENTIAL_RETRY_MS
      return (state.data?.refreshAfterSeconds ?? 25) * 1000
    },
    refetchOnWindowFocus: true,
    refetchOnReconnect: true,
  })
  const credential = query.data
  if (credential && Date.parse(credential.expiresAt) > now) {
    const total = credential.refreshAfterSeconds
    const elapsed = Math.floor((now - credential.receivedAt) / 1000)
    return {
      kind: 'ready',
      credential,
      refreshIn: Math.min(total, Math.max(0, total - elapsed)),
      // The last renewal failed, or waits for the network; the credential on screen still works.
      reconnecting: query.isError || query.fetchStatus === 'paused',
    }
  }
  // Offline, TanStack Query holds the renewal until the network comes back.
  if (query.fetchStatus === 'paused') return { kind: 'offline' }
  if (query.isError) return failure(query.error, () => void query.refetch())
  return { kind: 'loading' }
}
