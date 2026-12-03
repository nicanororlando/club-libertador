import { useId, useRef, useState, type FormEvent } from 'react'

import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { SelectField, type SelectOption } from '@/components/ui/SelectField'
import { membershipCopy } from '@/data/es-AR/membership'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import { PAUSE_MONTHS, type SubscriptionResponse } from '@/services/api-types'

import { billingErrorMessage } from './billingErrors'
import { usePauseSubscription } from './useSubscription'

const copy = membershipCopy.pauseDialog

const monthOptions: readonly SelectOption[] = Array.from(
  { length: PAUSE_MONTHS.max - PAUSE_MONTHS.min + 1 },
  (_, index) => {
    const months = PAUSE_MONTHS.min + index
    return { value: String(months), label: copy.monthOption(months) }
  },
)

interface PauseDialogProps {
  onClose: () => void
  onPaused: (subscription: SubscriptionResponse) => void
}

// Pauses the subscription for 1 to 12 months. It is rendered only while open.
export function PauseDialog({ onClose, onPaused }: PauseDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  const [months, setMonths] = useState(String(PAUSE_MONTHS.min))
  const pause = usePauseSubscription()
  useOpenOnMount(dialogRef)

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    pause.mutate(Number(months), {
      onSuccess: (subscription) => {
        dialogRef.current?.close()
        onPaused(subscription)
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
      <form onSubmit={submit} className="flex flex-col gap-6">
        <Heading level={3} as="h1" id={titleId}>
          {copy.title}
        </Heading>
        <p className="text-ink-muted">{copy.description}</p>
        <SelectField
          label={copy.months}
          options={monthOptions}
          value={months}
          hint={copy.monthsHint}
          onChange={(event) => setMonths(event.target.value)}
        />
        {pause.isError && (
          <p role="alert" className="text-error">
            {billingErrorMessage(pause.error)}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button type="submit" disabled={pause.isPending}>
            {pause.isPending ? copy.pending : copy.submit}
          </Button>
          <Button variant="outline" data-autofocus onClick={() => dialogRef.current?.close()}>
            {copy.cancel}
          </Button>
        </div>
      </form>
    </dialog>
  )
}
