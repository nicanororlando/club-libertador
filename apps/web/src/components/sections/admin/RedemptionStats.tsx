import { useSuspenseQuery } from '@tanstack/react-query'

import { insightsCopy } from '@/data/es-AR/insights'
import { formatNumber } from '@/lib/format'
import { getRedemptionStats } from '@/services/adminRedemptions'

import { adminKeys } from './adminKeys'

const copy = insightsCopy.stats

// Suspends while loading and throws on failure: render it inside a DashboardCard.
export function RedemptionStats() {
  const { data } = useSuspenseQuery({
    queryKey: adminKeys.redemptionStats,
    queryFn: ({ signal }) => getRedemptionStats(signal),
  })
  return (
    <dl className="grid grid-cols-2 gap-4">
      <div className="col-span-2 flex flex-col gap-1">
        <dt className="text-ink-subtle">{copy.today}</dt>
        <dd className="text-title text-ink">{formatNumber(data.today)}</dd>
      </div>
      <div className="flex flex-col gap-1">
        <dt className="text-ink-subtle">{copy.last7Days}</dt>
        <dd className="text-subtitle text-ink">{formatNumber(data.last7Days)}</dd>
      </div>
      <div className="flex flex-col gap-1">
        <dt className="text-ink-subtle">{copy.last30Days}</dt>
        <dd className="text-subtitle text-ink">{formatNumber(data.last30Days)}</dd>
      </div>
    </dl>
  )
}
