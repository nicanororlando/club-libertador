import { useMemo } from 'react'

import { Badge } from '@/components/ui/Badge'
import {
  DataTable,
  type DataTableColumn,
  type DataTableSort,
  type DataTableState,
} from '@/components/ui/DataTable'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { formatDate } from '@/lib/format'
import type { AdminBusinessesSort } from '@/services/adminCatalog'
import type { AdminBusinessResponse } from '@/services/api-types'

import type { BusinessListFilters } from '../adminKeys'
import { ListFooter } from '../ListFooter'
import { useAdminBusinessList } from './useAdminBusinesses'

const copy = adminCatalogCopy.businesses
type ColumnId = 'name' | 'category' | 'status' | 'visible' | 'createdAt'
type SortableColumn = 'name' | 'createdAt'

function toTableSort(sort: AdminBusinessesSort): DataTableSort<ColumnId> {
  const descending = sort.startsWith('-')
  return {
    columnId: (descending ? sort.slice(1) : sort) as SortableColumn,
    direction: descending ? 'desc' : 'asc',
  }
}

function toApiSort({ columnId, direction }: DataTableSort<ColumnId>): AdminBusinessesSort {
  const column: SortableColumn = columnId === 'name' ? 'name' : 'createdAt'
  return direction === 'desc' ? `-${column}` : column
}

function businessColumns(
  onOpen: (business: AdminBusinessResponse) => void,
): DataTableColumn<AdminBusinessResponse, ColumnId>[] {
  return [
    {
      id: 'name',
      header: copy.table.name,
      isRowHeader: true,
      sortable: true,
      cell: (business) => (
        <button
          type="button"
          onClick={() => onOpen(business)}
          className="rounded-control text-left font-medium text-primary underline-offset-4 hover:underline"
        >
          {business.name}
        </button>
      ),
    },
    { id: 'category', header: copy.table.category, cell: (business) => business.categoryName },
    {
      id: 'status',
      header: copy.table.status,
      cell: (business) => (
        <Badge tone={business.status === 'ACTIVE' ? 'teal' : 'neutral'}>
          {adminCatalogCopy.businessStatuses[business.status]}
        </Badge>
      ),
    },
    {
      id: 'visible',
      header: copy.table.visible,
      cell: (business) => (business.visible ? copy.visible : copy.hidden),
    },
    {
      id: 'createdAt',
      header: copy.table.createdAt,
      sortable: true,
      firstDirection: 'desc',
      className: 'whitespace-nowrap',
      cell: (business) => formatDate(business.createdAt),
    },
  ]
}

interface BusinessesTableProps {
  filters: BusinessListFilters
  onSortChange: (sort: AdminBusinessesSort) => void
  onOpenBusiness: (businessId: string) => void
}

// The businesses list: server-side search, filter, sort and paging ("Cargar más").
export function BusinessesTable({ filters, onSortChange, onOpenBusiness }: BusinessesTableProps) {
  const list = useAdminBusinessList(filters)
  const businesses = useMemo(
    () => list.data?.pages.flatMap((page) => page.items) ?? [],
    [list.data],
  )
  const total = list.data?.pages.at(-1)?.total ?? 0
  const columns = useMemo(
    () => businessColumns((business) => onOpenBusiness(business.id)),
    [onOpenBusiness],
  )
  const state: DataTableState = list.isError ? 'error' : list.isPending ? 'loading' : 'ready'

  return (
    <div className="flex flex-col gap-4">
      <DataTable
        caption={copy.table.caption}
        columns={columns}
        rows={businesses}
        rowKey={(business) => business.id}
        state={state}
        labels={copy.table}
        onRetry={() => void list.refetch()}
        sort={toTableSort(filters.sort)}
        onSortChange={(sort) => onSortChange(toApiSort(sort))}
      />
      {list.isSuccess && businesses.length > 0 && (
        <ListFooter
          countLabel={copy.count(businesses.length, total)}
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
