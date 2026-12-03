import { useId, useRef, useState, type FormEvent } from 'react'

import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { TextAreaField } from '@/components/ui/TextAreaField'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import { ADMIN_CATALOG_LIMITS, type AdminBusinessResponse } from '@/services/api-types'

import { adminCatalogErrorMessage } from '../catalogErrors'
import { useSuspendBusiness } from './useAdminBusinesses'

const copy = adminCatalogCopy.suspendDialog

function parseReason(value: string): string | undefined {
  const reason = value.trim()
  return reason.length > 0 && reason.length <= ADMIN_CATALOG_LIMITS.reasonMax ? reason : undefined
}

interface SuspendBusinessDialogProps {
  business: AdminBusinessResponse
  onClose: () => void
  onSuspended: (message: string) => void
}

// Suspends a business with the reason its owner reads. It is rendered only while open.
export function SuspendBusinessDialog({
  business,
  onClose,
  onSuspended,
}: SuspendBusinessDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  const [reason, setReason] = useState('')
  const [invalid, setInvalid] = useState(false)
  const suspend = useSuspendBusiness(business.id)
  useOpenOnMount(dialogRef)

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const parsed = parseReason(reason)
    setInvalid(parsed === undefined)
    if (parsed === undefined) {
      event.currentTarget.querySelector<HTMLElement>('[name="reason"]')?.focus()
      return
    }
    suspend.mutate(parsed, {
      onSuccess: () => {
        dialogRef.current?.close()
        onSuspended(copy.done)
      },
    })
  }

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      onClose={onClose}
      className="m-auto w-full max-w-lg modal-dialog rounded-card bg-surface p-6 text-ink shadow-panel"
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-6">
        <Heading level={3} as="h1" id={titleId}>
          {copy.title(business.name)}
        </Heading>
        <p className="text-ink-muted">{copy.description}</p>
        <TextAreaField
          label={copy.reason}
          name="reason"
          value={reason}
          maxLength={ADMIN_CATALOG_LIMITS.reasonMax}
          rows={3}
          hint={copy.reasonHint}
          error={invalid ? copy.reasonInvalid : undefined}
          required
          onChange={(event) => {
            setReason(event.target.value)
            setInvalid(false)
          }}
        />
        {suspend.isError && (
          <p role="alert" className="text-error">
            {adminCatalogErrorMessage(suspend.error)}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button type="submit" disabled={suspend.isPending}>
            {suspend.isPending ? copy.pending : copy.confirm}
          </Button>
          <Button variant="outline" data-autofocus onClick={() => dialogRef.current?.close()}>
            {copy.cancel}
          </Button>
        </div>
      </form>
    </dialog>
  )
}
