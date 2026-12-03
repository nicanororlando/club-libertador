import type { ReactNode } from 'react'

import { Heading } from '@/components/ui/Heading'
import { adminCopy } from '@/data/es-AR/admin'
import { formatDate } from '@/lib/format'
import type { AdminMemberDetail, MeSubscription } from '@/services/api-types'

import { planLabel, subscriptionLabel } from './memberLabels'

const copy = adminCopy.drawer

function yesNo(value: boolean): string {
  return value ? adminCopy.yes : adminCopy.no
}

function Detail({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-ink-subtle">{term}</dt>
      <dd className="break-words text-ink">{children}</dd>
    </div>
  )
}

export function DetailGroup({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="flex flex-col gap-3">
      <Heading level={4} as="h2">
        {title}
      </Heading>
      {children}
    </section>
  )
}

const subscriptionDates = ['paidThrough', 'trialEndsAt', 'pausedUntil', 'accessUntil'] as const

function SubscriptionDetails({ subscription }: { subscription: MeSubscription | null }) {
  if (!subscription) return <p className="text-ink-muted">{copy.noSubscription}</p>
  return (
    <dl className="grid gap-3 sm:grid-cols-2">
      <Detail term={copy.subscriptionStatus}>
        {subscriptionLabel({ subscriptionStatus: subscription.status })}
      </Detail>
      <Detail term={copy.plan}>{planLabel(subscription.plan)}</Detail>
      {subscriptionDates.map((field) => {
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

// What the admin needs to answer a member's question: account, access and subscription.
export function MemberDetails({ member }: { member: AdminMemberDetail }) {
  return (
    <>
      <DetailGroup title={copy.account}>
        <dl className="grid gap-3 sm:grid-cols-2">
          <Detail term={copy.email}>{member.email}</Detail>
          <Detail term={copy.emailVerified}>{yesNo(member.emailVerified)}</Detail>
          <Detail term={copy.createdAt}>{formatDate(member.createdAt)}</Detail>
          <Detail term={copy.trialUsed}>{yesNo(member.trialUsed)}</Detail>
        </dl>
      </DetailGroup>
      <DetailGroup title={copy.access}>
        <dl className="grid gap-3 sm:grid-cols-2">
          <Detail term={copy.plan}>{planLabel(member.plan)}</Detail>
          <Detail term={copy.entitled}>{yesNo(member.entitled)}</Detail>
        </dl>
      </DetailGroup>
      <DetailGroup title={copy.subscription}>
        <SubscriptionDetails subscription={member.subscription} />
      </DetailGroup>
    </>
  )
}
