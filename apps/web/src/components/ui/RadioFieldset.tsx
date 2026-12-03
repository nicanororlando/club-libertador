import { useId } from 'react'

import { cn } from '@/lib/cn'

export interface RadioOption<Value extends string> {
  value: Value
  label: string
}

interface RadioFieldsetProps<Value extends string> {
  legend: string
  options: readonly RadioOption<Value>[]
  value: Value
  onChange: (value: Value) => void
  disabled?: boolean
  className?: string
}

// A group of native radio buttons (arrow keys move the choice) with the brand accent.
export function RadioFieldset<Value extends string>({
  legend,
  options,
  value,
  onChange,
  disabled,
  className,
}: RadioFieldsetProps<Value>) {
  const name = useId()
  return (
    <fieldset className={cn('flex flex-col gap-2', className)} disabled={disabled}>
      <legend className="mb-2 font-medium text-ink">{legend}</legend>
      <div className="flex flex-wrap gap-x-6 gap-y-2">
        {options.map((option) => (
          <label key={option.value} className="flex min-h-11 items-center gap-2 text-ink">
            <input
              type="radio"
              name={name}
              value={option.value}
              checked={option.value === value}
              onChange={() => onChange(option.value)}
              className="size-5 accent-primary"
            />
            {option.label}
          </label>
        ))}
      </div>
    </fieldset>
  )
}
