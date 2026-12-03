import { useMutation } from '@tanstack/react-query'
import { useEffect, useRef } from 'react'

import { syncSubscription } from '@/services/subscription'

import { isLive } from './membershipState'
import type { ChangeProgress, MembershipChange } from './useMembershipChange'

export type CheckoutOutcome =
  | { kind: 'confirming' }
  | { kind: 'confirmed' }
  | { kind: 'processing' }
  | { kind: 'notCompleted' }
  | { kind: 'error'; error: unknown }

// Back from Mercado Pago (/membresia?checkout={id}): re-reads the subscription from Mercado Pago
// (so it works without webhooks) and, when this checkout went through, waits for the member to
// show it.
export function useCheckoutReturn(
  checkoutId: string | null,
  track: (change: MembershipChange) => void,
  progress: ChangeProgress | undefined,
): CheckoutOutcome | undefined {
  const sync = useMutation({ mutationFn: syncSubscription })
  const { mutate } = sync
  const synced = useRef<string>(undefined)

  useEffect(() => {
    if (!checkoutId || synced.current === checkoutId) return
    synced.current = checkoutId
    mutate(undefined, {
      onSuccess: (subscription) => {
        if (subscription?.id === checkoutId && isLive(subscription)) {
          track({ reason: 'checkout', subscription })
        }
      },
    })
  }, [checkoutId, mutate, track])

  if (!checkoutId) return undefined
  if (sync.isError) return { kind: 'error', error: sync.error }
  if (!sync.isSuccess) return { kind: 'confirming' }
  const subscription = sync.data
  if (subscription?.id !== checkoutId) return { kind: 'notCompleted' }
  if (!isLive(subscription)) {
    return subscription.status === 'PENDING' ? { kind: 'processing' } : { kind: 'notCompleted' }
  }
  if (progress === 'applied') return { kind: 'confirmed' }
  return progress === 'timedOut' ? { kind: 'processing' } : { kind: 'confirming' }
}
