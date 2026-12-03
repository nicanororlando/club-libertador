import { useSearchParams } from 'react-router'

import { MembershipActions } from '@/components/sections/membership/MembershipActions'
import { MembershipNotice } from '@/components/sections/membership/MembershipNotice'
import { MembershipSummary } from '@/components/sections/membership/MembershipSummary'
import { PaymentsTable } from '@/components/sections/membership/PaymentsTable'
import { useCheckoutReturn } from '@/components/sections/membership/useCheckoutReturn'
import { useMembershipChange } from '@/components/sections/membership/useMembershipChange'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { membershipCopy } from '@/data/es-AR/membership'
import { CHECKOUT_RETURN_PARAM } from '@/data/paths'
import { useViewer } from '@/features/session/useViewer'
import type { MeResponse } from '@/services/api-types'

function Membership({ me }: { me: MeResponse }) {
  const [searchParams] = useSearchParams()
  const membership = useMembershipChange(me.subscription)
  const checkout = useCheckoutReturn(
    searchParams.get(CHECKOUT_RETURN_PARAM),
    membership.track,
    membership.progress,
  )
  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <div className="flex flex-col gap-3">
        <Heading level={2} as="h1">
          {membershipCopy.title}
        </Heading>
        <p className="text-lead text-ink-muted">{membershipCopy.lead}</p>
      </div>
      <MembershipNotice change={membership.change} checkout={checkout} />
      <MembershipSummary
        subscription={membership.subscription}
        complimentary={me.complimentary}
        syncing={membership.syncing}
      />
      <MembershipActions subscription={membership.subscription} onChanged={membership.track} />
      <PaymentsTable />
    </div>
  )
}

export default function MembershipPage() {
  const viewer = useViewer()
  // The `session` guard renders this page only for a resolved member.
  if (viewer.kind !== 'member') return null
  return (
    <>
      <title>{membershipCopy.documentTitle}</title>
      <Section>
        <Membership me={viewer.me} />
      </Section>
    </>
  )
}
