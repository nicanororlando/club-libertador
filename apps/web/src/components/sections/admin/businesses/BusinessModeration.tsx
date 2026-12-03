import { useState, type ReactNode } from 'react'

import { Badge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { formatDate, formatDateTime } from '@/lib/format'
import type { AdminBusinessResponse } from '@/services/api-types'

import { DetailGroup } from '../members/MemberDetails'
import { ActivateBusinessDialog } from './ActivateBusinessDialog'
import { SuspendBusinessDialog } from './SuspendBusinessDialog'

const copy = adminCatalogCopy.businessDrawer

// club-api answers this date while the owner's paid subscription runs (no end date yet).
const RUNNING_PLAN_YEAR = 9999

function ownerPlanLabel(until: string | null): string {
  if (!until) return copy.ownerPlanNone
  if (new Date(until).getUTCFullYear() >= RUNNING_PLAN_YEAR) return copy.ownerPlanRunning
  return copy.ownerPlanUntil(formatDate(until))
}

function Detail({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-ink-subtle">{term}</dt>
      <dd className="break-words text-ink">{children}</dd>
    </div>
  )
}

interface BusinessModerationProps {
  business: AdminBusinessResponse
  // Announces what changed (for example "Suspendimos el comercio.").
  onDone: (message: string) => void
}

// The business's status for members, its owner's plan, and suspend or reactivate.
export function BusinessModeration({ business, onDone }: BusinessModerationProps) {
  const [dialog, setDialog] = useState<'suspend' | 'activate'>()
  const suspended = business.status === 'SUSPENDED'
  const close = () => setDialog(undefined)

  return (
    <DetailGroup title={copy.moderation}>
      <dl className="grid gap-3 sm:grid-cols-2">
        <Detail term={copy.status}>
          <Badge tone={suspended ? 'neutral' : 'teal'}>
            {adminCatalogCopy.businessStatuses[business.status]}
          </Badge>
        </Detail>
        <Detail term={copy.visible}>
          {business.visible
            ? adminCatalogCopy.businesses.visible
            : adminCatalogCopy.businesses.hidden}
        </Detail>
        <Detail term={copy.ownerPlan}>{ownerPlanLabel(business.ownerBusinessPlanUntil)}</Detail>
        <Detail term={copy.ownerMember}>{business.ownerMemberId}</Detail>
        {suspended && business.suspendedAt && (
          <Detail term={copy.suspendedOn}>{formatDateTime(business.suspendedAt)}</Detail>
        )}
        {suspended && business.suspendedReason && (
          <Detail term={copy.suspendedReason}>{business.suspendedReason}</Detail>
        )}
      </dl>
      <div>
        <Button variant="outline" onClick={() => setDialog(suspended ? 'activate' : 'suspend')}>
          {suspended ? copy.activate : copy.suspend}
        </Button>
      </div>
      {dialog === 'suspend' && (
        <SuspendBusinessDialog business={business} onClose={close} onSuspended={onDone} />
      )}
      {dialog === 'activate' && (
        <ActivateBusinessDialog business={business} onClose={close} onActivated={onDone} />
      )}
    </DetailGroup>
  )
}
