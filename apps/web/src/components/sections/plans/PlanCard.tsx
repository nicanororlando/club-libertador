import { Check } from 'lucide-react'
import type { ReactNode } from 'react'

import { Badge } from '@/components/ui/Badge'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { plansCopy } from '@/data/es-AR/plans'
import { cn } from '@/lib/cn'
import { formatPrice } from '@/lib/format'
import type { PlanResponse } from '@/services/api-types'

interface PlanCardProps {
  plan: PlanResponse
  showFreeMonths: boolean
  action: ReactNode
}

export function PlanCard({ plan, showFreeMonths, action }: PlanCardProps) {
  return (
    <Card as="li" className={cn('flex flex-col gap-6', plan.highlighted && 'border-primary')}>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Heading level={3} as="h2">
          {plan.displayName}
        </Heading>
        {plan.highlighted && <Badge>{plansCopy.highlighted}</Badge>}
      </div>
      <p className="flex items-baseline gap-2">
        <span className="text-title">{formatPrice(plan.priceArs)}</span>
        <span className="text-ink-subtle">{plansCopy.perMonth}</span>
      </p>
      {showFreeMonths && plan.freeMonths > 0 && (
        <Badge tone="teal" className="self-start">
          {plansCopy.freeMonths(plan.freeMonths)}
        </Badge>
      )}
      <ul className="flex flex-1 flex-col gap-3">
        {plan.features.map((feature) => (
          <li key={feature} className="flex gap-3 text-ink-muted">
            <Check aria-hidden="true" className="mt-1 size-4 shrink-0 text-primary" />
            <span>{feature}</span>
          </li>
        ))}
      </ul>
      {action}
    </Card>
  )
}
