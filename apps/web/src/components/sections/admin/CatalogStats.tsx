import { useSuspenseQuery } from '@tanstack/react-query'

import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { formatNumber } from '@/lib/format'
import { getCatalogStats } from '@/services/adminCatalog'
import type { CatalogStatsResponse } from '@/services/api-types'

import { adminKeys } from './adminKeys'

const copy = adminCatalogCopy.stats

const figures: readonly { key: keyof CatalogStatsResponse; label: string }[] = [
  { key: 'totalBusinesses', label: copy.totalBusinesses },
  { key: 'visibleBusinesses', label: copy.visibleBusinesses },
  { key: 'suspendedBusinesses', label: copy.suspendedBusinesses },
  { key: 'visiblePromotions', label: copy.visiblePromotions },
]

// Suspends while loading and throws on failure: render it inside a DashboardCard.
export function CatalogStats() {
  const { data } = useSuspenseQuery({
    queryKey: adminKeys.catalogStats,
    queryFn: ({ signal }) => getCatalogStats(signal),
  })
  return (
    <dl className="grid grid-cols-2 gap-4">
      {figures.map(({ key, label }) => (
        <div key={key} className="flex flex-col gap-1">
          <dt className="text-ink-subtle">{label}</dt>
          <dd className="text-subtitle text-ink">{formatNumber(data[key])}</dd>
        </div>
      ))}
    </dl>
  )
}
