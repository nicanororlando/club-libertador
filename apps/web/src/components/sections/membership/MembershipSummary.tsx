import type { ReactNode } from 'react'

import { Badge, type BadgeTone } from '@/components/ui/Badge'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { membershipCopy } from '@/data/es-AR/membership'
import { clock } from '@/lib/clock'
import { formatDate } from '@/lib/format'
import type { MeComplimentary, MeSubscription } from '@/services/api-types'

import { membershipState, planName, type MembershipState } from './membershipState'

const copy = membershipCopy.summary
const statuses = membershipCopy.statuses

function statusLabel(state: MembershipState): string {
  switch (state.kind) {
    case 'none':
      return statuses.none
    case 'active':
      return statuses.active
    case 'trial':
      return statuses.trial(formatDate(state.until))
    case 'paused':
      return state.until ? statuses.paused(formatDate(state.until)) : statuses.pausedOpen
    case 'pastDue':
      return statuses.pastDue
    case 'cancelled':
      return state.accessUntil
        ? statuses.cancelled(formatDate(state.accessUntil))
        : statuses.cancelledEnded
  }
}

const tones: Record<MembershipState['kind'], BadgeTone> = {
  none: 'neutral',
  active: 'teal',
  trial: 'teal',
  paused: 'neutral',
  pastDue: 'lime',
  cancelled: 'neutral',
}

function Detail({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-ink-subtle">{term}</dt>
      <dd className="text-ink">{children}</dd>
    </div>
  )
}

const dateFields = ['paidThrough', 'trialEndsAt', 'pausedUntil', 'accessUntil'] as const

function SubscriptionDetails({ subscription }: { subscription: MeSubscription }) {
  return (
    <dl className="grid gap-4 sm:grid-cols-2">
      <Detail term={copy.plan}>{planName(subscription.plan)}</Detail>
      {dateFields.map((field) => {
        const date = subscription[field]
        return date ? (
          <Detail key={field} term={copy[field]}>
            {formatDate(date)}
          </Detail>
        ) : null
      })}
    </dl>
  )
}

interface MembershipSummaryProps {
  subscription: MeSubscription | null
  complimentary: MeComplimentary | null
  // The member hasn't caught up with the last change yet.
  syncing: boolean
}

export function MembershipSummary({
  subscription,
  complimentary,
  syncing,
}: MembershipSummaryProps) {
  const state = membershipState(subscription, clock.now())
  return (
    <Card className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <Heading level={4} as="h2">
          {copy.title}
        </Heading>
        <Badge tone={tones[state.kind]}>{statusLabel(state)}</Badge>
      </div>
      {subscription ? (
        <SubscriptionDetails subscription={subscription} />
      ) : (
        <p className="text-ink-muted">{copy.none}</p>
      )}
      {state.kind === 'pastDue' && <p className="text-ink-muted">{copy.pastDue}</p>}
      {complimentary && (
        <p className="text-ink-muted">
          {copy.complimentary(planName(complimentary.plan), formatDate(complimentary.until))}
        </p>
      )}
      {syncing && <p className="text-ink-subtle">{copy.syncing}</p>}
    </Card>
  )
}
