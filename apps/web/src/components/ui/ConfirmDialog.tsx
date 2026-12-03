import { useId, type RefObject } from 'react'

import { Button } from './Button'
import { Heading } from './Heading'

interface ConfirmDialogProps {
  dialogRef: RefObject<HTMLDialogElement | null>
  title: string
  description: string
  confirmLabel: string
  pendingLabel: string
  cancelLabel: string
  pending: boolean
  // Why the last attempt failed.
  error?: string
  onConfirm: () => void
  onClose?: () => void
}

// Asks before an action: a native modal <dialog> (open it with openDialog) with the safe action
// (Cancel) focused first.
export function ConfirmDialog({
  dialogRef,
  title,
  description,
  confirmLabel,
  pendingLabel,
  cancelLabel,
  pending,
  error,
  onConfirm,
  onClose,
}: ConfirmDialogProps) {
  const titleId = useId()
  const descriptionId = useId()
  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      aria-describedby={descriptionId}
      onClose={onClose}
      className="m-auto w-full max-w-lg modal-dialog rounded-card bg-surface p-6 text-ink shadow-panel"
    >
      <div className="flex flex-col gap-6">
        <Heading level={3} as="h1" id={titleId}>
          {title}
        </Heading>
        <p id={descriptionId} className="text-ink-muted">
          {description}
        </p>
        {error && (
          <p role="alert" className="text-error">
            {error}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button onClick={onConfirm} disabled={pending}>
            {pending ? pendingLabel : confirmLabel}
          </Button>
          <Button variant="outline" data-autofocus onClick={() => dialogRef.current?.close()}>
            {cancelLabel}
          </Button>
        </div>
      </div>
    </dialog>
  )
}
