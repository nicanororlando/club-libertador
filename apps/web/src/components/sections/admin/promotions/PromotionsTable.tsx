import { Pencil, Trash2 } from 'lucide-react'
import { useMemo } from 'react'

import { Badge, type BadgeTone } from '@/components/ui/Badge'
import { DataTable, type DataTableColumn, type DataTableState } from '@/components/ui/DataTable'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { clock } from '@/lib/clock'
import { formatDate, formatNumber } from '@/lib/format'
import type { AdminPromotionResponse, PromotionStatus } from '@/services/api-types'

import type { PromotionListFilters } from '../adminKeys'
import { ListFooter } from '../ListFooter'
import { RowActionButton } from '../RowActionButton'
import { canDelete, canEdit, shownStatus } from './promotionStatus'
import { useAdminPromotionList } from './useAdminPromotions'

const copy = adminCatalogCopy.promotions
type ColumnId = 'title' | 'business' | 'status' | 'expiresAt' | 'views' | 'actions'

const statusTones: Record<PromotionStatus, BadgeTone> = {
  ACTIVE: 'teal',
  ENDED: 'neutral',
  DELETED: 'neutral',
}

export interface PromotionRowActions {
  onEdit: (promotion: AdminPromotionResponse) => void
  onDelete: (promotion: AdminPromotionResponse) => void
}

function StatusCell({ promotion, now }: { promotion: AdminPromotionResponse; now: number }) {
  const status = shownStatus(promotion, now)
  return (
    <span className="flex flex-wrap items-center gap-2">
      <Badge tone={statusTones[status]}>{adminCatalogCopy.promotionStatuses[status]}</Badge>
      {promotion.lastEditedByAdmin && <Badge tone="lime">{copy.editedByAdmin}</Badge>}
    </span>
  )
}

function promotionColumns(
  { onEdit, onDelete }: PromotionRowActions,
  now: number,
): DataTableColumn<AdminPromotionResponse, ColumnId>[] {
  return [
    {
      id: 'title',
      header: copy.table.title,
      isRowHeader: true,
      cell: (promotion) => <span className="font-medium">{promotion.title}</span>,
    },
    { id: 'business', header: copy.table.business, cell: (promotion) => promotion.businessName },
    {
      id: 'status',
      header: copy.table.status,
      cell: (promotion) => <StatusCell promotion={promotion} now={now} />,
    },
    {
      id: 'expiresAt',
      header: copy.table.expiresAt,
      className: 'whitespace-nowrap',
      cell: (promotion) => formatDate(promotion.expiresAt),
    },
    {
      id: 'views',
      header: copy.table.views,
      cell: (promotion) => formatNumber(promotion.viewCount),
    },
    {
      id: 'actions',
      header: copy.table.actions,
      className: 'w-0 whitespace-nowrap',
      cell: (promotion) => (
        <span className="flex gap-1">
          {canEdit(promotion, now) && (
            <RowActionButton
              icon={Pencil}
              label={copy.edit(promotion.title)}
              onClick={() => onEdit(promotion)}
            />
          )}
          {canDelete(promotion) && (
            <RowActionButton
              icon={Trash2}
              label={copy.delete(promotion.title)}
              onClick={() => onDelete(promotion)}
            />
          )}
        </span>
      ),
    },
  ]
}

interface PromotionsTableProps extends PromotionRowActions {
  filters: PromotionListFilters
}

// Every business's promotions, newest first, with edit and delete per row and "Cargar más".
export function PromotionsTable({ filters, onEdit, onDelete }: PromotionsTableProps) {
  const list = useAdminPromotionList(filters)
  const promotions = useMemo(
    () => list.data?.pages.flatMap((page) => page.items) ?? [],
    [list.data],
  )
  const total = list.data?.pages.at(-1)?.total ?? 0
  const columns = useMemo(
    () => promotionColumns({ onEdit, onDelete }, clock.now()),
    [onEdit, onDelete],
  )
  const state: DataTableState = list.isError ? 'error' : list.isPending ? 'loading' : 'ready'

  return (
    <div className="flex flex-col gap-4">
      <DataTable
        caption={copy.table.caption}
        columns={columns}
        rows={promotions}
        rowKey={(promotion) => promotion.id}
        state={state}
        labels={copy.table}
        onRetry={() => void list.refetch()}
      />
      {list.isSuccess && promotions.length > 0 && (
        <ListFooter
          countLabel={copy.count(promotions.length, total)}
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
