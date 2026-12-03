import { useCallback, useState } from 'react'

import { CancelSubscriptionDialog } from '@/components/sections/membership/CancelSubscriptionDialog'
import { isLive, planName } from '@/components/sections/membership/membershipState'
import { MembershipNotice } from '@/components/sections/membership/MembershipNotice'
import { useMembershipChange } from '@/components/sections/membership/useMembershipChange'
import { Button } from '@/components/ui/Button'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { membershipCopy } from '@/data/es-AR/membership'
import { paths } from '@/data/paths'
import { useViewer } from '@/features/session/useViewer'
import type { MeResponse } from '@/services/api-types'

const copy = membershipCopy.cancelPage

function CancelMembership({ me }: { me: MeResponse }) {
  const membership = useMembershipChange(me.subscription)
  const [confirming, setConfirming] = useState(false)
  const closeDialog = useCallback(() => setConfirming(false), [])
  const { subscription } = membership

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <div className="flex flex-col gap-3">
        <Heading level={2} as="h1">
          {copy.title}
        </Heading>
        <p className="text-lead text-ink-muted">{copy.lead}</p>
      </div>
      <MembershipNotice change={membership.change} checkout={undefined} />
      <Card className="flex flex-col items-start gap-4">
        {subscription && isLive(subscription) ? (
          <>
            <p className="text-ink">{copy.current(planName(subscription.plan))}</p>
            <Button onClick={() => setConfirming(true)}>{copy.action}</Button>
          </>
        ) : (
          <>
            {!membership.change && <p className="text-ink">{copy.nothing}</p>}
            <ButtonLink to={paths.membership} variant="outline">
              {copy.toMembership}
            </ButtonLink>
          </>
        )}
      </Card>
      {confirming && (
        <CancelSubscriptionDialog
          onClose={closeDialog}
          onCancelled={(updated) => membership.track({ reason: 'cancel', subscription: updated })}
        />
      )}
    </div>
  )
}

// The "botón de baja": cancelling is as direct as subscribing (consumer rule, security.md §3).
export default function CancelMembershipPage() {
  const viewer = useViewer()
  // The `session` guard renders this page only for a resolved member.
  if (viewer.kind !== 'member') return null
  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <CancelMembership me={viewer.me} />
      </Section>
    </>
  )
}
