import { staticPlanTeaser } from '@/data/es-AR/plans'
import type {
  MeSubscription,
  PlanCode,
  SubscriptionResponse,
  SubscriptionStatus,
} from '@/services/api-types'

// What the status badge says about the member's subscription.
export type MembershipState =
  | { kind: 'none' }
  | { kind: 'active' }
  | { kind: 'trial'; until: string }
  | { kind: 'paused'; until: string | null }
  | { kind: 'pastDue' }
  | { kind: 'cancelled'; accessUntil: string | null }

function isFuture(iso: string | null, now: number): iso is string {
  return iso !== null && new Date(iso).getTime() > now
}

export function membershipState(subscription: MeSubscription | null, now: number): MembershipState {
  if (!subscription) return { kind: 'none' }
  switch (subscription.status) {
    case 'ACTIVE':
      return isFuture(subscription.trialEndsAt, now)
        ? { kind: 'trial', until: subscription.trialEndsAt }
        : { kind: 'active' }
    case 'PAUSED':
      return { kind: 'paused', until: subscription.pausedUntil }
    case 'PAST_DUE':
      return { kind: 'pastDue' }
    case 'CANCELLED':
      return {
        kind: 'cancelled',
        accessUntil: isFuture(subscription.accessUntil, now) ? subscription.accessUntil : null,
      }
  }
}

// Mercado Pago still has these open: they can be paused, resumed or cancelled, and checking out
// the same plan again is refused (409 subscription_active).
const liveStatuses: readonly string[] = [
  'ACTIVE',
  'PAST_DUE',
  'PAUSED',
] satisfies SubscriptionStatus[]

export function isLive(subscription: { status: string } | null): boolean {
  return subscription !== null && liveStatuses.includes(subscription.status)
}

export function isCurrentPlan(subscription: MeSubscription | null, plan: PlanCode): boolean {
  return isLive(subscription) && subscription?.plan === plan
}

const memberStatuses: readonly string[] = [
  'ACTIVE',
  'PAST_DUE',
  'PAUSED',
  'CANCELLED',
] satisfies SubscriptionStatus[]

function isMemberStatus(status: string): status is SubscriptionStatus {
  return memberStatuses.includes(status)
}

// Billing's answer to an action, as the member's subscription shows it once its events arrive
// (a PENDING or EXPIRED subscription isn't the member's current one).
export function toMeSubscription(billing: SubscriptionResponse): MeSubscription | null {
  if (!isMemberStatus(billing.status)) return null
  const { status, plan, trialEndsAt, pausedUntil, paidThrough, accessUntil } = billing
  return { status, plan, trialEndsAt, pausedUntil, paidThrough, accessUntil }
}

export function sameSubscription(a: MeSubscription | null, b: MeSubscription | null): boolean {
  return a?.status === b?.status && a?.plan === b?.plan
}

export function planName(code: PlanCode): string {
  return staticPlanTeaser.find((plan) => plan.code === code)?.displayName ?? code
}
