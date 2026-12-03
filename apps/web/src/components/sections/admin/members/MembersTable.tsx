import { useMemo } from 'react'

import { Badge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import {
  DataTable,
  type DataTableColumn,
  type DataTableSort,
  type DataTableState,
} from '@/components/ui/DataTable'
import { adminCopy } from '@/data/es-AR/admin'
import { formatDate } from '@/lib/format'
import type { AdminMembersSort } from '@/services/adminMembers'
import type { AdminMemberSummary } from '@/services/api-types'

import type { MemberListFilters } from '../adminKeys'
import { planLabel, subscriptionLabel } from './memberLabels'
import { useAdminMemberList } from './useAdminMembers'

const copy = adminCopy.members
type ColumnId = 'name' | 'email' | 'plan' | 'status' | 'createdAt'
type SortableColumn = 'email' | 'createdAt'

function toTableSort(sort: AdminMembersSort): DataTableSort<ColumnId> {
  const descending = sort.startsWith('-')
  return {
    columnId: (descending ? sort.slice(1) : sort) as SortableColumn,
    direction: descending ? 'desc' : 'asc',
  }
}

function toApiSort({ columnId, direction }: DataTableSort<ColumnId>): AdminMembersSort {
  const column: SortableColumn = columnId === 'email' ? 'email' : 'createdAt'
  return direction === 'desc' ? `-${column}` : column
}

function memberColumns(
  onOpen: (member: AdminMemberSummary) => void,
): DataTableColumn<AdminMemberSummary, ColumnId>[] {
  return [
    {
      id: 'name',
      header: copy.table.name,
      isRowHeader: true,
      cell: (member) => (
        <span className="flex items-center gap-2">
          <button
            type="button"
            onClick={() => onOpen(member)}
            className="rounded-control text-left font-medium text-primary underline-offset-4 hover:underline"
          >
            {member.displayName}
          </button>
          {member.isAdmin && <Badge tone="teal">{copy.table.admin}</Badge>}
        </span>
      ),
    },
    {
      id: 'email',
      header: copy.table.email,
      sortable: true,
      cell: (member) => <span className="break-all">{member.email}</span>,
    },
    { id: 'plan', header: copy.table.plan, cell: (member) => planLabel(member.plan) },
    {
      id: 'status',
      header: copy.table.status,
      cell: (member) => (
        <span className="flex flex-wrap items-center gap-2">
          {subscriptionLabel(member)}
          {member.complimentaryUntil && (
            <Badge tone="lime">{adminCopy.statuses.COMPLIMENTARY}</Badge>
          )}
        </span>
      ),
    },
    {
      id: 'createdAt',
      header: copy.table.createdAt,
      sortable: true,
      firstDirection: 'desc',
      className: 'whitespace-nowrap',
      cell: (member) => formatDate(member.createdAt),
    },
  ]
}

interface MembersTableProps {
  filters: MemberListFilters
  onSortChange: (sort: AdminMembersSort) => void
  onOpenMember: (memberId: string) => void
}

// The members list: server-side search, filter, sort and paging ("Cargar más").
export function MembersTable({ filters, onSortChange, onOpenMember }: MembersTableProps) {
  const list = useAdminMemberList(filters)
  const members = useMemo(() => list.data?.pages.flatMap((page) => page.members) ?? [], [list.data])
  const total = list.data?.pages.at(-1)?.total ?? 0
  const columns = useMemo(() => memberColumns((member) => onOpenMember(member.id)), [onOpenMember])
  const state: DataTableState = list.isError ? 'error' : list.isPending ? 'loading' : 'ready'

  return (
    <div className="flex flex-col gap-4">
      <DataTable
        caption={copy.table.caption}
        columns={columns}
        rows={members}
        rowKey={(member) => member.id}
        state={state}
        labels={copy.table}
        onRetry={() => void list.refetch()}
        sort={toTableSort(filters.sort)}
        onSortChange={(sort) => onSortChange(toApiSort(sort))}
      />
      {list.isSuccess && members.length > 0 && (
        <div className="flex flex-wrap items-center justify-between gap-4">
          <output className="text-ink-muted">{copy.count(members.length, total)}</output>
          {list.hasNextPage && (
            <Button
              variant="outline"
              disabled={list.isFetchingNextPage}
              onClick={() => void list.fetchNextPage()}
            >
              {list.isFetchingNextPage ? copy.loadingMore : copy.loadMore}
            </Button>
          )}
        </div>
      )}
    </div>
  )
}
