import { useRef } from 'react'

import { ConfirmDialog } from '@/components/ui/ConfirmDialog'
import { promotionCopy } from '@/data/es-AR/promotion'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'

import { promotionErrorMessage } from './promotionErrors'
import { useDeletePromotion } from './usePromotion'

const copy = promotionCopy.deleteDialog

interface DeletePromotionDialogProps {
  onClose: () => void
  onDeleted: (message: string) => void
}

// Confirms deleting the active promotion (members stop seeing it at once).
export function DeletePromotionDialog({ onClose, onDeleted }: DeletePromotionDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const deletion = useDeletePromotion()
  useOpenOnMount(dialogRef)

  return (
    <ConfirmDialog
      dialogRef={dialogRef}
      title={copy.title}
      description={copy.description}
      confirmLabel={copy.confirm}
      pendingLabel={copy.pending}
      cancelLabel={copy.cancel}
      pending={deletion.isPending}
      error={deletion.isError ? promotionErrorMessage(deletion.error) : undefined}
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
