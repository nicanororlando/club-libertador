import { useId } from 'react'

import { TextField } from '@/components/ui/TextField'
import { businessCopy, businessDays } from '@/data/es-AR/business'
import { BUSINESS_DAYS, BUSINESS_LIMITS, type BusinessDay } from '@/services/api-types'

import type { BusinessFormErrors, DayHours } from './businessFormValues'

const form = businessCopy.form

interface HoursFieldsetProps {
  hours: Record<BusinessDay, DayHours>
  errors: BusinessFormErrors
  disabled: boolean
  onChange: (day: BusinessDay, hours: DayHours) => void
}

// Opening hours per day: the hours as free text, or "Cerrado".
export function HoursFieldset({ hours, errors, disabled, onChange }: HoursFieldsetProps) {
  const hintId = useId()
  const errorId = useId()
  return (
    <fieldset
      className="flex flex-col gap-4"
      aria-describedby={errors.hours ? `${hintId} ${errorId}` : hintId}
      disabled={disabled}
    >
      <legend className="mb-2 font-medium text-ink">{form.hours}</legend>
      <p id={hintId} className="text-ink-subtle">
        {form.hoursHint}
      </p>
      {errors.hours && (
        <p id={errorId} className="text-error">
          {errors.hours}
        </p>
      )}
      {BUSINESS_DAYS.map((day) => {
        const { closed, text } = hours[day]
        return (
          <div key={day} className="flex flex-wrap items-start gap-x-4 gap-y-2">
            <TextField
              label={businessDays[day]}
              name={`hours-${day}`}
              value={text}
              disabled={closed}
              maxLength={BUSINESS_LIMITS.hoursMax}
              autoComplete="off"
              error={errors[day]}
              className="min-w-0 flex-1 basis-60"
              onChange={(event) => onChange(day, { closed, text: event.target.value })}
            />
            <label className="flex min-h-13 items-center gap-2 text-ink sm:mt-8">
              <input
                type="checkbox"
                checked={closed}
                aria-label={form.closedOn(businessDays[day])}
                className="size-5 accent-primary"
                onChange={(event) => onChange(day, { closed: event.target.checked, text })}
              />
              {form.closed}
            </label>
          </div>
        )
      })}
    </fieldset>
  )
}
