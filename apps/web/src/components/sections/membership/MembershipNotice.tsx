import { membershipCopy } from '@/data/es-AR/membership'
import { clock } from '@/lib/clock'
import { cn } from '@/lib/cn'
import { formatDate } from '@/lib/format'

import { billingErrorMessage } from './billingErrors'
import type { CheckoutOutcome } from './useCheckoutReturn'
import type { MembershipChange } from './useMembershipChange'

const done = membershipCopy.done

function changeMessage({ reason, subscription }: MembershipChange): string {
  switch (reason) {
    case 'pause':
      return subscription.pausedUntil ? done.pause(formatDate(subscription.pausedUntil)) : ''
    case 'resume':
      return done.resume
    case 'cancel': {
      const { accessUntil } = subscription
      const keepsAccess = accessUntil !== null && new Date(accessUntil).getTime() > clock.now()
      return keepsAccess ? done.cancelWithAccess(formatDate(accessUntil)) : done.cancel
    }
    case 'checkout':
      return ''
  }
}

function checkoutMessage(outcome: CheckoutOutcome): string {
  return outcome.kind === 'error' ? '' : membershipCopy.checkout[outcome.kind]
}

interface MembershipNoticeProps {
  change: MembershipChange | undefined
  checkout: CheckoutOutcome | undefined
}

// The result of the last change: the checkout the member came back from, or an action on this
// page (the most recent one wins).
export function MembershipNotice({ change, checkout }: MembershipNoticeProps) {
  const actionDone = change && change.reason !== 'checkout'
  const message = actionDone ? changeMessage(change) : checkout ? checkoutMessage(checkout) : ''
  return (
    <>
      {/* Stays mounted (as sr-only while empty) so each message is announced. */}
      <output className={cn('block text-lead text-primary', !message && 'sr-only')}>
        {message}
      </output>
      {!actionDone && checkout?.kind === 'error' && (
        <p role="alert" className="text-error">
          {billingErrorMessage(checkout.error)}
        </p>
      )}
    </>
  )
}
