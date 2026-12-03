import { useId, useState, type FormEvent, type RefObject } from 'react'

import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { SelectField, type SelectOption } from '@/components/ui/SelectField'
import { TextField } from '@/components/ui/TextField'
import { adminCopy } from '@/data/es-AR/admin'
import { staticPlanTeaser } from '@/data/es-AR/plans'
import { COMPLIMENTARY_MONTHS, type AdminMemberDetail, type PlanCode } from '@/services/api-types'

import { adminErrorMessage } from './memberLabels'
import { useGrantComplimentary } from './useAdminMembers'

const copy = adminCopy.grantDialog
const defaultMonths = '3'

const planOptions: readonly SelectOption[] = staticPlanTeaser.map((plan) => ({
  value: plan.code,
  label: plan.displayName,
}))

function parseMonths(value: string): number | undefined {
  const months = Number(value)
  const { min, max } = COMPLIMENTARY_MONTHS
  return Number.isInteger(months) && months >= min && months <= max ? months : undefined
}

function isPlanCode(value: string): value is PlanCode {
  return staticPlanTeaser.some((plan) => plan.code === value)
}

interface ComplimentaryDialogProps {
  dialogRef: RefObject<HTMLDialogElement | null>
  member: AdminMemberDetail
  onGranted: () => void
}

// Grants (or extends) complimentary access: 1–24 months of a plan, without touching Mercado Pago.
export function ComplimentaryDialog({ dialogRef, member, onGranted }: ComplimentaryDialogProps) {
  const titleId = useId()
  const [months, setMonths] = useState(defaultMonths)
  const [plan, setPlan] = useState<PlanCode>(
    member.complimentary?.plan ?? member.plan ?? 'CUSTOMER',
  )
  const [monthsInvalid, setMonthsInvalid] = useState(false)
  const grant = useGrantComplimentary(member.id)

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const parsed = parseMonths(months)
    if (parsed === undefined) {
      setMonthsInvalid(true)
      event.currentTarget.querySelector<HTMLInputElement>('[name="months"]')?.focus()
      return
    }
    grant.mutate(
      { months: parsed, plan },
      {
        onSuccess: () => {
          dialogRef.current?.close()
          onGranted()
        },
      },
    )
  }

  const reset = () => {
    setMonths(defaultMonths)
    setMonthsInvalid(false)
    grant.reset()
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
          {copy.title(member.displayName)}
        </Heading>
        <p className="text-ink-muted">{copy.description}</p>
        <TextField
          label={copy.months}
          name="months"
          type="number"
          inputMode="numeric"
          min={COMPLIMENTARY_MONTHS.min}
          max={COMPLIMENTARY_MONTHS.max}
          step={1}
          value={months}
          onChange={(event) => {
            setMonths(event.target.value)
            setMonthsInvalid(false)
          }}
          hint={copy.monthsHint}
          error={monthsInvalid ? copy.monthsInvalid : undefined}
          required
        />
        <SelectField
          label={copy.plan}
          options={planOptions}
          value={plan}
          onChange={(event) => {
            if (isPlanCode(event.target.value)) setPlan(event.target.value)
          }}
        />
        {grant.isError && (
          <p role="alert" className="text-error">
            {adminErrorMessage(grant.error)}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button type="submit" disabled={grant.isPending}>
            {grant.isPending ? copy.pending : copy.submit}
          </Button>
          <Button variant="outline" data-autofocus onClick={() => dialogRef.current?.close()}>
            {copy.cancel}
          </Button>
        </div>
      </form>
    </dialog>
  )
}
