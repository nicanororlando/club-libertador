import { cn } from '@/lib/cn'

interface ToggleChipProps {
  label: string
  pressed: boolean
  onClick: () => void
  disabled?: boolean
}

// A pressable filter or choice chip (aria-pressed), as in the feed's category filter.
export function ToggleChip({ label, pressed, onClick, disabled }: ToggleChipProps) {
  return (
    <button
      type="button"
      aria-pressed={pressed}
      onClick={onClick}
      disabled={disabled}
      className={cn(
        'min-h-11 shrink-0 rounded-chip border px-4 text-button whitespace-nowrap transition-colors duration-(--duration-fast) ease-soft disabled:opacity-60',
        pressed
          ? 'border-primary bg-primary text-surface'
          : 'border-border-strong bg-surface text-ink hover:border-ink-subtle',
      )}
    >
      {label}
    </button>
  )
}
