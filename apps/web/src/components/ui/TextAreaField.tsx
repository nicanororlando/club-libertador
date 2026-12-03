import { useId, type TextareaHTMLAttributes } from 'react'

import { cn } from '@/lib/cn'

export interface TextAreaFieldProps extends Omit<
  TextareaHTMLAttributes<HTMLTextAreaElement>,
  'id'
> {
  label: string
  hint?: string
  error?: string
}

// A labelled multi-line text input, like TextField.
export function TextAreaField({ label, hint, error, className, ...props }: TextAreaFieldProps) {
  const id = useId()
  const hintId = `${id}-hint`
  const errorId = `${id}-error`
  const describedBy = [hint && hintId, error && errorId].filter(Boolean).join(' ') || undefined

  return (
    <div className={cn('flex flex-col gap-2', className)}>
      <label htmlFor={id} className="font-medium text-ink">
        {label}
      </label>
      <textarea
        id={id}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy}
        className="min-h-32 rounded-control border border-border-strong bg-surface px-4 py-3 text-ink aria-invalid:border-error"
        {...props}
      />
      {hint && (
        <p id={hintId} className="text-ink-subtle">
          {hint}
        </p>
      )}
      {error && (
        <p id={errorId} className="text-error">
          {error}
        </p>
      )}
    </div>
  )
}
