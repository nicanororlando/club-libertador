import { useRef } from 'react'

import { ConfirmDialog } from '@/components/ui/ConfirmDialog'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import type { AdminPromotionResponse } from '@/services/api-types'

import { adminCatalogErrorMessage } from '../catalogErrors'
import { useDeleteAdminPromotion } from './useAdminPromotions'

const copy = adminCatalogCopy.deleteDialog

interface DeleteAdminPromotionDialogProps {
  promotion: AdminPromotionResponse
  onClose: () => void
  onDeleted: (message: string) => void
}

// Confirms removing a promotion (members stop seeing it at once). Rendered only while open.
export function DeleteAdminPromotionDialog({
  promotion,
  onClose,
  onDeleted,
}: DeleteAdminPromotionDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const deletion = useDeleteAdminPromotion(promotion.id)
  useOpenOnMount(dialogRef)

  return (
    <ConfirmDialog
      dialogRef={dialogRef}
      title={copy.title(promotion.title)}
      description={copy.description}
      confirmLabel={copy.confirm}
      pendingLabel={copy.pending}
      cancelLabel={copy.cancel}
      pending={deletion.isPending}
      error={deletion.isError ? adminCatalogErrorMessage(deletion.error) : undefined}
      onClose={onClose}
      onConfirm={() =>
        deletion.mutate(undefined, {
          onSuccess: () => {
            dialogRef.current?.close()
            onDeleted(copy.done)
          },
        })
      }
    />
  )
}
