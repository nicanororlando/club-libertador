import { Plus } from 'lucide-react'
import { useCallback, useState } from 'react'

import { CategoriesTable } from '@/components/sections/admin/categories/CategoriesTable'
import { CategoryFormDialog } from '@/components/sections/admin/categories/CategoryFormDialog'
import { categoryErrorMessage } from '@/components/sections/admin/categories/categoryErrors'
import {
  moveUpdates,
  nextSortOrder,
  type MoveDirection,
} from '@/components/sections/admin/categories/categoryOrder'
import { DeleteCategoryDialog } from '@/components/sections/admin/categories/DeleteCategoryDialog'
import {
  useAdminCategories,
  useMoveCategory,
} from '@/components/sections/admin/categories/useAdminCategories'
import { Button } from '@/components/ui/Button'
import type { DataTableState } from '@/components/ui/DataTable'
import { Heading } from '@/components/ui/Heading'
import { adminCategoriesCopy as copy } from '@/data/es-AR/adminCategories'
import { cn } from '@/lib/cn'
import type { CategoryResponse } from '@/services/api-types'

type OpenDialog =
  | { kind: 'create' }
  | { kind: 'edit'; category: CategoryResponse }
  | { kind: 'delete'; category: CategoryResponse }

const noCategories: CategoryResponse[] = []

export default function AdminCategoriesPage() {
  const list = useAdminCategories()
  const move = useMoveCategory()
  const [dialog, setDialog] = useState<OpenDialog>()
  const [done, setDone] = useState('')
  const categories = list.data ?? noCategories
  const state: DataTableState = list.isError ? 'error' : list.isPending ? 'loading' : 'ready'

  const closeDialog = useCallback(() => setDialog(undefined), [])
  const onEdit = useCallback((category: CategoryResponse) => {
    setDialog({ kind: 'edit', category })
  }, [])
  const onDelete = useCallback((category: CategoryResponse) => {
    setDialog({ kind: 'delete', category })
  }, [])
  const { mutate } = move
  const onMove = useCallback(
    (index: number, direction: MoveDirection) => {
      const name = categories[index]?.name ?? ''
      setDone('')
      mutate(moveUpdates(categories, index, direction), {
        onSuccess: () => setDone(copy.actions.moved(name)),
      })
    },
    [categories, mutate],
  )

  return (
    <>
      <title>{copy.documentTitle}</title>
      <div className="flex flex-col gap-8">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <div className="flex flex-col gap-3">
            <Heading level={2} as="h1">
              {copy.title}
            </Heading>
            <p className="text-ink-muted">{copy.description}</p>
          </div>
          <Button onClick={() => setDialog({ kind: 'create' })}>
            <Plus aria-hidden="true" className="size-5" />
            {copy.create}
          </Button>
        </div>
        {/* Stays mounted (as sr-only while empty) so each message is announced. */}
        <output className={cn('block text-primary', !done && 'sr-only')}>{done}</output>
        {move.isError && (
          <p role="alert" className="text-error">
            {categoryErrorMessage(move.error)}
          </p>
        )}
        <CategoriesTable
          categories={categories}
          state={state}
          onRetry={() => void list.refetch()}
          moving={move.isPending}
          onMove={onMove}
          onEdit={onEdit}
          onDelete={onDelete}
        />
      </div>
      {dialog?.kind === 'create' && (
        <CategoryFormDialog
          defaultSortOrder={nextSortOrder(categories)}
          onClose={closeDialog}
          onSaved={setDone}
        />
      )}
      {dialog?.kind === 'edit' && (
        <CategoryFormDialog
          key={dialog.category.id}
          category={dialog.category}
          defaultSortOrder={dialog.category.sortOrder}
          onClose={closeDialog}
          onSaved={setDone}
        />
      )}
      {dialog?.kind === 'delete' && (
        <DeleteCategoryDialog
          key={dialog.category.id}
          category={dialog.category}
          onClose={closeDialog}
          onDeleted={setDone}
        />
      )}
    </>
  )
}
