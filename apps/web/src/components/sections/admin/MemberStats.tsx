import { useSuspenseQuery } from '@tanstack/react-query'

import { adminCopy } from '@/data/es-AR/admin'
import { formatNumber } from '@/lib/format'
import { getMemberStats } from '@/services/adminMembers'
import type { MemberStatsResponse } from '@/services/api-types'

import { adminKeys } from './adminKeys'

const copy = adminCopy.dashboard.memberStats

const figures: readonly { key: keyof MemberStatsResponse; label: string }[] = [
  { key: 'totalMembers', label: copy.total },
  { key: 'entitledMembers', label: copy.entitled },
  { key: 'payingMembers', label: copy.paying },
  { key: 'complimentaryMembers', label: copy.complimentary },
]

// Suspends while loading and throws on failure: render it inside a DashboardCard.
export function MemberStats() {
  const { data } = useSuspenseQuery({
    queryKey: adminKeys.memberStats,
    queryFn: ({ signal }) => getMemberStats(signal),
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
