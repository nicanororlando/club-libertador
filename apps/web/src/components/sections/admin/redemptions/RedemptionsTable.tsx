import { useMemo } from 'react'

import { Badge } from '@/components/ui/Badge'
import { DataTable, type DataTableColumn, type DataTableState } from '@/components/ui/DataTable'
import { insightsCopy } from '@/data/es-AR/insights'
import { formatDateTime } from '@/lib/format'
import type { AdminRedemptionsFilters } from '@/services/adminRedemptions'
import type { AdminRedemptionResponse } from '@/services/api-types'

import { ListFooter } from '../ListFooter'
import { useAdminRedemptionList } from './useAdminRedemptions'

const copy = insightsCopy.admin
type ColumnId = 'redeemedAt' | 'business' | 'promotion' | 'member' | 'method'

const columns: readonly DataTableColumn<AdminRedemptionResponse, ColumnId>[] = [
  {
    id: 'redeemedAt',
    header: copy.table.redeemedAt,
    isRowHeader: true,
    className: 'whitespace-nowrap',
    cell: (redemption) => formatDateTime(redemption.redeemedAt),
  },
  { id: 'business', header: copy.table.business, cell: (redemption) => redemption.businessName },
  {
    id: 'promotion',
    header: copy.table.promotion,
    cell: (redemption) => redemption.promotionTitle,
  },
  { id: 'member', header: copy.table.member, cell: (redemption) => redemption.memberDisplayName },
  {
    id: 'method',
    header: copy.table.method,
    cell: (redemption) => (
      <Badge tone={redemption.method === 'QR' ? 'teal' : 'neutral'}>
        {copy.methods[redemption.method]}
      </Badge>
    ),
  },
]

interface RedemptionsTableProps {
  filters: AdminRedemptionsFilters
  // An invalid date range asks nothing from the API.
  enabled: boolean
}

// The redemptions of the chosen days and business, newest first, with "Cargar más".
export function RedemptionsTable({ filters, enabled }: RedemptionsTableProps) {
  const list = useAdminRedemptionList(filters, enabled)
  const redemptions = useMemo(
    () => list.data?.pages.flatMap((page) => page.items) ?? [],
    [list.data],
  )
  const total = list.data?.pages.at(-1)?.total ?? 0
  const state: DataTableState = list.isError ? 'error' : list.isPending ? 'loading' : 'ready'

  return (
    <div className="flex flex-col gap-4">
      <DataTable
        caption={copy.table.caption}
        columns={columns}
        rows={enabled ? redemptions : []}
        rowKey={(redemption) => redemption.id}
        state={enabled ? state : 'ready'}
        labels={copy.table}
        onRetry={() => void list.refetch()}
      />
      {enabled && list.isSuccess && redemptions.length > 0 && (
        <ListFooter
          countLabel={copy.count(redemptions.length, total)}
          hasMore={list.hasNextPage}
          loadingMore={list.isFetchingNextPage}
          loadMoreLabel={copy.loadMore}
          loadingMoreLabel={copy.loadingMore}
          onLoadMore={() => void list.fetchNextPage()}
        />
      )}
    </div>
  )
}
