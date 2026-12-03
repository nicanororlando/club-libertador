import { useRef } from 'react'

import { ConfirmDialog } from '@/components/ui/ConfirmDialog'
import { adminCategoriesCopy } from '@/data/es-AR/adminCategories'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import type { CategoryResponse } from '@/services/api-types'

import { categoryErrorMessage } from './categoryErrors'
import { useDeleteCategory } from './useAdminCategories'

const copy = adminCategoriesCopy.deleteDialog

interface DeleteCategoryDialogProps {
  category: CategoryResponse
  onClose: () => void
  onDeleted: (message: string) => void
}

// Confirms a deletion; the API refuses it (409) while a business uses the category.
export function DeleteCategoryDialog({ category, onClose, onDeleted }: DeleteCategoryDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const deletion = useDeleteCategory(category.id)
  useOpenOnMount(dialogRef)

  return (
    <ConfirmDialog
      dialogRef={dialogRef}
      title={copy.title(category.name)}
      description={copy.description}
      confirmLabel={copy.confirm}
      pendingLabel={copy.pending}
      cancelLabel={copy.cancel}
      pending={deletion.isPending}
      error={deletion.isError ? categoryErrorMessage(deletion.error) : undefined}
      onClose={onClose}
      onConfirm={() =>
        deletion.mutate(undefined, {
          onSuccess: () => {
            dialogRef.current?.close()
            onDeleted(copy.done(category.name))
          },
        })
      }
    />
  )
}
