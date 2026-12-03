import type { ReactNode } from 'react'

import { Badge } from '@/components/ui/Badge'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { businessCopy } from '@/data/es-AR/business'
import { paths } from '@/data/paths'
import type { BusinessResponse } from '@/services/api-types'

import { HoursList } from './HoursList'

const copy = businessCopy.summary

function Detail({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-ink-subtle">{term}</dt>
      <dd className="break-words text-ink">{children}</dd>
    </div>
  )
}

// Why members can't see the business: suspended by the club, or the owner's plan lapsed.
function HiddenReason({ business }: { business: BusinessResponse }) {
  if (business.status === 'SUSPENDED') return <p className="text-ink-muted">{copy.suspended}</p>
  return (
    <div className="flex flex-col items-start gap-3">
      <p className="text-ink-muted">{copy.planLapsed}</p>
      <ButtonLink to={paths.plans}>{copy.renew}</ButtonLink>
    </div>
  )
}

interface BusinessSummaryProps {
  business: BusinessResponse
  // The owner holds a business plan (editing needs it).
  canEdit: boolean
}

export function BusinessSummary({ business, canEdit }: BusinessSummaryProps) {
  return (
    <Card className="flex flex-col gap-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <Heading level={4} as="h2">
          {business.name}
        </Heading>
        <Badge tone={business.visible ? 'teal' : 'neutral'}>
          {business.visible ? copy.visible : copy.hidden}
        </Badge>
      </div>
      {!business.visible && <HiddenReason business={business} />}
      <dl className="grid gap-4 sm:grid-cols-2">
        <Detail term={copy.category}>{business.categoryName}</Detail>
        <Detail term={copy.phone}>{business.phone}</Detail>
        <Detail term={copy.address}>{business.address}</Detail>
      </dl>
      <div className="flex flex-col gap-2">
        <Heading level={4} as="h3">
          {copy.hours}
        </Heading>
        <HoursList hours={business.hours} closedLabel={copy.closed} />
      </div>
      {canEdit && business.status === 'ACTIVE' && (
        <div className="flex flex-wrap gap-3">
          <ButtonLink to={paths.businessPromotion}>{copy.promotion}</ButtonLink>
          <ButtonLink to={paths.businessDevices} variant="outline">
            {copy.devices}
          </ButtonLink>
          <ButtonLink to={paths.businessProfile} variant="outline">
            {copy.edit}
          </ButtonLink>
        </div>
      )}
    </Card>
  )
}
