import { useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useState } from 'react'

import { sessionKeys } from '@/features/session/useMe'
import { clock } from '@/lib/clock'
import type { MeSubscription, SubscriptionResponse } from '@/services/api-types'
import { billingKeys } from '@/services/subscription'

import { sameSubscription, toMeSubscription } from './membershipState'

export const MEMBERSHIP_POLL_MS = 3000
export const MEMBERSHIP_POLL_LIMIT_MS = 30_000

export type ChangeReason = 'checkout' | 'pause' | 'resume' | 'cancel'

export interface MembershipChange {
  reason: ChangeReason
  // Billing's answer: the subscription as it is now.
  subscription: SubscriptionResponse
}

export type ChangeProgress = 'waiting' | 'applied' | 'timedOut'

interface PendingChange {
  subscription: SubscriptionResponse
  // When billing answered (clock.now()), to stop waiting after MEMBERSHIP_POLL_LIMIT_MS.
  since: number
}

// Records billing's answer to a change (pause, resume, cancel, a new or changed plan) and re-reads
// the member. Every page that shows the membership waits for the member to catch up with it, so
// moving to another page right after a change never shows the old subscription.
export function recordBillingChange(queryClient: QueryClient, subscription: SubscriptionResponse) {
  const pending: PendingChange = { subscription, since: clock.now() }
  queryClient.setQueryData(billingKeys.pendingChange, pending)
  return queryClient.invalidateQueries({ queryKey: sessionKeys.me })
}

function clearPendingChange(queryClient: QueryClient) {
  queryClient.setQueryData(billingKeys.pendingChange, null)
}

function usePendingChange(): PendingChange | undefined {
  const { data } = useQuery<PendingChange | null>({
    queryKey: billingKeys.pendingChange,
    queryFn: () => null,
    // Written only by recordBillingChange, never fetched.
    enabled: false,
    staleTime: Infinity,
  })
  return data ?? undefined
}

// Billing answers at once, but the member (GET /users/me: status, plan, entitlement) catches up a
// few seconds later through the outbox. After a change this re-reads the member every 3 s, for up
// to 30 s, until it shows the change, and meanwhile shows billing's answer.
export function useMembershipChange(current: MeSubscription | null) {
  const queryClient = useQueryClient()
  // The change made on this page, for its notice.
  const [change, setChange] = useState<MembershipChange>()
  const pending = usePendingChange()
  const expected = pending ? toMeSubscription(pending.subscription) : null
  const applied = pending !== undefined && sameSubscription(current, expected)
  const waiting = pending !== undefined && !applied

  useEffect(() => {
    if (!waiting) return
    const poll = setInterval(
      () => void queryClient.invalidateQueries({ queryKey: sessionKeys.me }),
      MEMBERSHIP_POLL_MS,
    )
    return () => clearInterval(poll)
  }, [waiting, queryClient])

  useEffect(() => {
    if (!pending) return
    const remaining = Math.max(0, pending.since + MEMBERSHIP_POLL_LIMIT_MS - clock.now())
    const limit = setTimeout(() => clearPendingChange(queryClient), remaining)
    return () => clearTimeout(limit)
  }, [pending, queryClient])

  useEffect(() => {
    if (!applied) return
    clearPendingChange(queryClient)
    void queryClient.invalidateQueries({ queryKey: billingKeys.payments })
  }, [applied, queryClient])

  const track = useCallback(
    (next: MembershipChange) => {
      setChange(next)
      void recordBillingChange(queryClient, next.subscription)
    },
    [queryClient],
  )

  let progress: ChangeProgress | undefined
  if (change) {
    if (sameSubscription(current, toMeSubscription(change.subscription))) progress = 'applied'
    else progress = waiting ? 'waiting' : 'timedOut'
  }
  return {
    change,
    progress,
    // The member hasn't caught up with the last change yet.
    syncing: waiting,
    subscription: waiting ? expected : current,
    track,
  }
}
