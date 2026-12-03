import { useRef } from 'react'

import { ConfirmDialog } from '@/components/ui/ConfirmDialog'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import type { AdminBusinessResponse } from '@/services/api-types'

import { adminCatalogErrorMessage } from '../catalogErrors'
import { useActivateBusiness } from './useAdminBusinesses'

const copy = adminCatalogCopy.activateDialog

interface ActivateBusinessDialogProps {
  business: AdminBusinessResponse
  onClose: () => void
  onActivated: (message: string) => void
}

// Confirms reactivating a suspended business. It is rendered only while open.
export function ActivateBusinessDialog({
  business,
  onClose,
  onActivated,
}: ActivateBusinessDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const activate = useActivateBusiness(business.id)
  useOpenOnMount(dialogRef)

  return (
    <ConfirmDialog
      dialogRef={dialogRef}
      title={copy.title(business.name)}
      description={copy.description}
      confirmLabel={copy.confirm}
      pendingLabel={copy.pending}
      cancelLabel={copy.cancel}
      pending={activate.isPending}
      error={activate.isError ? adminCatalogErrorMessage(activate.error) : undefined}
      onClose={onClose}
      onConfirm={() =>
        activate.mutate(undefined, {
          onSuccess: () => {
            dialogRef.current?.close()
            onActivated(copy.done)
          },
        })
      }
    />
  )
}
