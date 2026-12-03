import type { LucideIcon } from 'lucide-react'

interface RowActionButtonProps {
  icon: LucideIcon
  // Names the action and its row (for example "Editar Restaurantes"); also the tooltip.
  label: string
  disabled?: boolean
  onClick: () => void
}

// An icon button for a row of an admin table.
export function RowActionButton({ icon: Icon, label, disabled, onClick }: RowActionButtonProps) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      disabled={disabled}
      onClick={onClick}
      className="inline-flex size-11 items-center justify-center rounded-control text-ink-muted hover:bg-surface-muted hover:text-ink disabled:pointer-events-none disabled:opacity-60"
    >
      <Icon aria-hidden="true" className="size-5" />
    </button>
  )
}
