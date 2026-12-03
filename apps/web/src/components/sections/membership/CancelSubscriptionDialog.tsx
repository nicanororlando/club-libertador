import { useRef } from 'react'

import { ConfirmDialog } from '@/components/ui/ConfirmDialog'
import { membershipCopy } from '@/data/es-AR/membership'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import type { SubscriptionResponse } from '@/services/api-types'

import { billingErrorMessage } from './billingErrors'
import { useCancelSubscription } from './useSubscription'

const copy = membershipCopy.cancelDialog

interface CancelSubscriptionDialogProps {
  onClose: () => void
  onCancelled: (subscription: SubscriptionResponse) => void
}

// Confirms the cancellation ("botón de baja"). It is rendered only while open.
export function CancelSubscriptionDialog({ onClose, onCancelled }: CancelSubscriptionDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const cancellation = useCancelSubscription()
  useOpenOnMount(dialogRef)

  return (
    <ConfirmDialog
      dialogRef={dialogRef}
      title={copy.title}
      description={copy.description}
      confirmLabel={copy.confirm}
      pendingLabel={copy.pending}
      cancelLabel={copy.cancel}
      pending={cancellation.isPending}
      error={cancellation.isError ? billingErrorMessage(cancellation.error) : undefined}
      onClose={onClose}
      onConfirm={() =>
        cancellation.mutate(undefined, {
          onSuccess: (subscription) => {
            dialogRef.current?.close()
            onCancelled(subscription)
          },
        })
      }
    />
  )
}
