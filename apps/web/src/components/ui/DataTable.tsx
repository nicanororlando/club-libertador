import { ArrowDown, ArrowUp, ArrowUpDown } from 'lucide-react'
import { useId, type ReactNode } from 'react'

import { cn } from '@/lib/cn'

import { LoadError } from './LoadError'

export type SortDirection = 'asc' | 'desc'

export interface DataTableSort<ColumnId extends string = string> {
  columnId: ColumnId
  direction: SortDirection
}

export interface DataTableColumn<Row, ColumnId extends string = string> {
  id: ColumnId
  header: string
  cell: (row: Row) => ReactNode
  sortable?: boolean
  // The direction of the first click on this column (ascending by default).
  firstDirection?: SortDirection
  // The column that names each row (a row header for assistive technologies).
  isRowHeader?: boolean
  className?: string
}

export interface DataTableLabels {
  loading: string
  empty: string
  error: string
  retry: string
}

export type DataTableState = 'loading' | 'error' | 'ready'

interface DataTableProps<Row, ColumnId extends string> {
  caption: string
  columns: readonly DataTableColumn<Row, ColumnId>[]
  rows: readonly Row[]
  rowKey: (row: Row) => string
  state: DataTableState
  labels: DataTableLabels
  onRetry?: () => void
  // Sorting is controlled: the table shows `sort` and asks for a new one (for example from the API).
  sort?: DataTableSort<ColumnId>
  onSortChange?: (sort: DataTableSort<ColumnId>) => void
}

const ariaSort = { asc: 'ascending', desc: 'descending' } as const
const sortIcons = { asc: ArrowUp, desc: ArrowDown } as const
const cellClasses = 'px-4 py-3 align-middle'

function nextSort<ColumnId extends string>(
  column: Pick<DataTableColumn<unknown, ColumnId>, 'id' | 'firstDirection'>,
  current: DataTableSort<ColumnId> | undefined,
): DataTableSort<ColumnId> {
  if (current?.columnId === column.id) {
    return { columnId: column.id, direction: current.direction === 'asc' ? 'desc' : 'asc' }
  }
  return { columnId: column.id, direction: column.firstDirection ?? 'asc' }
}

function SortButton({
  header,
  direction,
  onClick,
}: {
  header: string
  direction: SortDirection | undefined
  onClick: () => void
}) {
  const Icon = direction ? sortIcons[direction] : ArrowUpDown
  return (
    <button
      type="button"
      onClick={onClick}
      className="-mx-2 inline-flex min-h-11 items-center gap-1 rounded-control px-2 hover:bg-surface-muted hover:text-ink"
    >
      {header}
      <Icon aria-hidden="true" className={cn('size-4', !direction && 'text-ink-subtle')} />
    </button>
  )
}

function StateRow({ colSpan, children }: { colSpan: number; children: ReactNode }) {
  return (
    <tr>
      <td colSpan={colSpan} className="px-4 py-8 text-center text-ink-subtle">
        {children}
      </td>
    </tr>
  )
}

// A reusable list table: sortable headers (buttons, with aria-sort), and loading, empty and error
// states. It scrolls sideways on narrow screens and the scroll area is keyboard-focusable.
export function DataTable<Row, ColumnId extends string>({
  caption,
  columns,
  rows,
  rowKey,
  state,
  labels,
  onRetry,
  sort,
  onSortChange,
}: DataTableProps<Row, ColumnId>) {
  const captionId = useId()
  const columnCount = columns.length

  return (
    <section
      aria-labelledby={captionId}
      // A scrollable region must be reachable from the keyboard (axe scrollable-region-focusable).
      // oxlint-disable-next-line jsx-a11y/no-noninteractive-tabindex
      tabIndex={0}
      className="overflow-x-auto rounded-card border border-border bg-surface"
    >
      <table className="w-full border-collapse text-left">
        <caption id={captionId} className="sr-only">
          {caption}
        </caption>
        <thead className="border-b border-border bg-surface-subtle text-ink-muted">
          <tr>
            {columns.map((column) => {
              const direction = sort?.columnId === column.id ? sort.direction : undefined
              return (
                <th
                  key={column.id}
                  scope="col"
                  aria-sort={direction ? ariaSort[direction] : undefined}
                  className={cn(cellClasses, 'font-medium whitespace-nowrap', column.className)}
                >
                  {column.sortable && onSortChange ? (
                    <SortButton
                      header={column.header}
                      direction={direction}
                      onClick={() => onSortChange(nextSort(column, sort))}
                    />
                  ) : (
                    column.header
                  )}
                </th>
              )
            })}
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {rows.map((row) => (
            <tr key={rowKey(row)}>
              {columns.map((column) => {
                const Cell = column.isRowHeader ? 'th' : 'td'
                return (
                  <Cell
                    key={column.id}
                    scope={column.isRowHeader ? 'row' : undefined}
                    className={cn(cellClasses, 'font-normal text-ink', column.className)}
                  >
                    {column.cell(row)}
                  </Cell>
                )
              })}
            </tr>
          ))}
          {state === 'loading' && rows.length === 0 && (
            <StateRow colSpan={columnCount}>
              <output>{labels.loading}</output>
            </StateRow>
          )}
          {state === 'ready' && rows.length === 0 && (
            <StateRow colSpan={columnCount}>{labels.empty}</StateRow>
          )}
          {state === 'error' && (
            <StateRow colSpan={columnCount}>
              <div className="flex justify-center text-left">
                <LoadError
                  message={labels.error}
                  retryLabel={labels.retry}
                  onRetry={() => onRetry?.()}
                />
              </div>
            </StateRow>
          )}
        </tbody>
      </table>
    </section>
  )
}
