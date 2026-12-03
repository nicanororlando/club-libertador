import { useMutation } from '@tanstack/react-query'
import { useId, useState, type FormEvent, type RefObject } from 'react'

import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { TextField } from '@/components/ui/TextField'
import { accountCopy } from '@/data/es-AR/account'
import { paths } from '@/data/paths'
import { useSession } from '@/features/session/sessionContext'
import { ACCOUNT_DELETION_CONFIRMATION } from '@/services/api-types'
import { ApiError } from '@/services/http'
import { deleteMyAccount } from '@/services/users'

const copy = accountCopy.delete.dialog

function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.code === 'deletion_in_progress') return copy.errors.deletion_in_progress
    if (error.code === 'confirmation_required') return copy.mismatch
    if (error.code === 'rate_limited') return copy.errors.rate_limited
  }
  return copy.errors.default
}

// The delete confirmation: a native modal <dialog> (opened with openDialog) with
// the consequences and the typed confirmation ELIMINAR. On success the member is signed out
// and sent to the farewell page.
export function DeleteAccountDialog({
  dialogRef,
}: {
  dialogRef: RefObject<HTMLDialogElement | null>
}) {
  const titleId = useId()
  const { signOut } = useSession()
  const [confirmation, setConfirmation] = useState('')
  const [mismatch, setMismatch] = useState(false)
  const deletion = useMutation({
    mutationFn: deleteMyAccount,
    onSuccess: () => signOut(paths.accountDeleted),
  })

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (confirmation.trim() !== ACCOUNT_DELETION_CONFIRMATION) {
      setMismatch(true)
      return
    }
    deletion.mutate()
  }

  const reset = () => {
    setConfirmation('')
    setMismatch(false)
    deletion.reset()
  }

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      onClose={reset}
      className="m-auto w-full max-w-lg modal-dialog rounded-card bg-surface p-6 text-ink shadow-panel"
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-6">
        <Heading level={3} as="h1" id={titleId}>
          {copy.title}
        </Heading>
        <ul className="flex list-disc flex-col gap-2 pl-5 text-ink-muted">
          {copy.consequences.map((consequence) => (
            <li key={consequence}>{consequence}</li>
          ))}
        </ul>
        <TextField
          label={copy.confirmLabel}
          value={confirmation}
          onChange={(event) => {
            setConfirmation(event.target.value)
            setMismatch(false)
          }}
          error={mismatch ? copy.mismatch : undefined}
          autoComplete="off"
          autoCapitalize="characters"
          spellCheck={false}
          maxLength={20}
          required
        />
        {deletion.isError && (
          <p role="alert" className="text-error">
            {errorMessage(deletion.error)}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button type="submit" variant="primary" disabled={deletion.isPending}>
            {deletion.isPending ? copy.pending : copy.submit}
          </Button>
          <Button variant="outline" data-autofocus onClick={() => dialogRef.current?.close()}>
            {copy.cancel}
          </Button>
        </div>
      </form>
    </dialog>
  )
}
