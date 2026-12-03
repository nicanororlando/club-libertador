import { useState, type FormEvent } from 'react'

import { Button } from '@/components/ui/Button'
import { SelectField, type SelectOption } from '@/components/ui/SelectField'
import { TextField } from '@/components/ui/TextField'
import { businessCopy } from '@/data/es-AR/business'
import { useCategories } from '@/hooks/useCategories'
import {
  BUSINESS_DAYS,
  BUSINESS_LIMITS,
  type BusinessDay,
  type BusinessRequest,
} from '@/services/api-types'

import { businessErrorMessage } from './businessErrors'
import {
  serverFieldErrors,
  validateBusinessForm,
  type BusinessFormErrors,
  type BusinessFormValues,
  type DayHours,
} from './businessFormValues'
import { HoursFieldset } from './HoursFieldset'

const form = businessCopy.form

// The name of the first field to fix, in form order.
function firstInvalid(errors: BusinessFormErrors): string {
  const [first = ''] = Object.keys(errors)
  return (BUSINESS_DAYS as readonly string[]).includes(first) ? `hours-${first}` : first
}

function useCategoryOptions(): { options: SelectOption[]; hint?: string } {
  const categories = useCategories()
  const placeholder = { value: '', label: form.categoryPlaceholder }
  const options = (categories.data ?? []).map((category) => ({
    value: category.id,
    label: category.name,
  }))
  const hint = categories.isPending
    ? form.categoriesLoading
    : categories.isError
      ? form.categoriesError
      : undefined
  return { options: [placeholder, ...options], hint }
}

interface BusinessFormProps {
  initial: BusinessFormValues
  submitLabel: string
  pendingLabel: string
  pending: boolean
  // The last failed save, shown on its fields (400) or above the buttons.
  error: unknown
  disabled?: boolean
  // The message for a failed save; the owner's wording by default.
  errorMessage?: (error: unknown) => string
  onSubmit: (body: BusinessRequest) => void
}

// The business profile form, shared by registration, the owner's edits and the admins' edits.
export function BusinessForm({
  initial,
  submitLabel,
  pendingLabel,
  pending,
  error,
  disabled = false,
  errorMessage = businessErrorMessage,
  onSubmit,
}: BusinessFormProps) {
  const [values, setValues] = useState(initial)
  const [errors, setErrors] = useState<BusinessFormErrors>({})
  const categories = useCategoryOptions()
  const shown = { ...serverFieldErrors(error), ...errors }

  const set = <Field extends keyof BusinessFormValues>(
    field: Field,
    value: BusinessFormValues[Field],
  ) => setValues((current) => ({ ...current, [field]: value }))
  const setDay = (day: BusinessDay, hours: DayHours) =>
    setValues((current) => ({ ...current, hours: { ...current.hours, [day]: hours } }))

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const result = validateBusinessForm(values)
    setErrors(result.ok ? {} : result.errors)
    if (result.ok) {
      onSubmit(result.body)
      return
    }
    event.currentTarget
      .querySelector<HTMLElement>(`[name="${firstInvalid(result.errors)}"]`)
      ?.focus()
  }

  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-6">
      <TextField
        label={form.name}
        name="name"
        value={values.name}
        maxLength={BUSINESS_LIMITS.nameMax}
        autoComplete="organization"
        error={shown.name}
        disabled={disabled}
        required
        onChange={(event) => set('name', event.target.value)}
      />
      <SelectField
        label={form.category}
        name="categoryId"
        options={categories.options}
        value={values.categoryId}
        hint={categories.hint}
        error={shown.categoryId}
        disabled={disabled}
        required
        onChange={(event) => set('categoryId', event.target.value)}
      />
      <TextField
        label={form.address}
        name="address"
        value={values.address}
        maxLength={BUSINESS_LIMITS.addressMax}
        autoComplete="street-address"
        error={shown.address}
        disabled={disabled}
        required
        onChange={(event) => set('address', event.target.value)}
      />
      <TextField
        label={form.phone}
        name="phone"
        type="tel"
        inputMode="tel"
        value={values.phone}
        maxLength={BUSINESS_LIMITS.phoneMax}
        autoComplete="tel"
        hint={form.phoneHint}
        error={shown.phone}
        disabled={disabled}
        required
        onChange={(event) => set('phone', event.target.value)}
      />
      <HoursFieldset hours={values.hours} errors={shown} disabled={disabled} onChange={setDay} />
      {Boolean(error) && (
        <p role="alert" className="text-error">
          {errorMessage(error)}
        </p>
      )}
      <Button type="submit" className="self-start" disabled={disabled || pending}>
        {pending ? pendingLabel : submitLabel}
      </Button>
    </form>
  )
}
