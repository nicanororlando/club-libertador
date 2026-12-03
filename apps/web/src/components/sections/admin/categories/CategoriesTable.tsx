import { ArrowDown, ArrowUp, Pencil, Trash2 } from 'lucide-react'
import { useMemo } from 'react'

import { DataTable, type DataTableColumn, type DataTableState } from '@/components/ui/DataTable'
import { adminCategoriesCopy } from '@/data/es-AR/adminCategories'
import type { CategoryResponse } from '@/services/api-types'

import { RowActionButton as ActionButton } from '../RowActionButton'
import type { MoveDirection } from './categoryOrder'

const copy = adminCategoriesCopy
type ColumnId = 'name' | 'sortOrder' | 'actions'

export interface CategoryRowActions {
  // Moving is disabled while a move is saved.
  moving: boolean
  onMove: (index: number, direction: MoveDirection) => void
  onEdit: (category: CategoryResponse) => void
  onDelete: (category: CategoryResponse) => void
}

function categoryColumns(
  count: number,
  { moving, onMove, onEdit, onDelete }: CategoryRowActions,
  indexOf: (category: CategoryResponse) => number,
): DataTableColumn<CategoryResponse, ColumnId>[] {
  return [
    { id: 'name', header: copy.table.name, isRowHeader: true, cell: (category) => category.name },
    { id: 'sortOrder', header: copy.table.sortOrder, cell: (category) => category.sortOrder },
    {
      id: 'actions',
      header: copy.table.actions,
      className: 'w-0 whitespace-nowrap',
      cell: (category) => {
        const index = indexOf(category)
        return (
          <span className="flex gap-1">
            <ActionButton
              icon={ArrowUp}
              label={copy.actions.moveUp(category.name)}
              disabled={moving || index === 0}
              onClick={() => onMove(index, 'up')}
            />
            <ActionButton
              icon={ArrowDown}
              label={copy.actions.moveDown(category.name)}
              disabled={moving || index === count - 1}
              onClick={() => onMove(index, 'down')}
            />
            <ActionButton
              icon={Pencil}
              label={copy.actions.edit(category.name)}
              onClick={() => onEdit(category)}
            />
            <ActionButton
              icon={Trash2}
              label={copy.actions.delete(category.name)}
              onClick={() => onDelete(category)}
            />
          </span>
        )
      },
    },
  ]
}

interface CategoriesTableProps extends CategoryRowActions {
  categories: readonly CategoryResponse[]
  state: DataTableState
  onRetry: () => void
}

// The categories in display order, with move, edit and delete actions per row.
export function CategoriesTable({ categories, state, onRetry, ...actions }: CategoriesTableProps) {
  const { moving, onMove, onEdit, onDelete } = actions
  const columns = useMemo(
    () =>
      categoryColumns(categories.length, { moving, onMove, onEdit, onDelete }, (category) =>
        categories.indexOf(category),
      ),
    [categories, moving, onMove, onEdit, onDelete],
  )
  return (
    <DataTable
      caption={copy.table.caption}
      columns={columns}
      rows={categories}
      rowKey={(category) => category.id}
      state={state}
      labels={copy.table}
      onRetry={onRetry}
    />
  )
}
