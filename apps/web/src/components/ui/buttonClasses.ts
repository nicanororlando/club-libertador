import { cn } from '@/lib/cn'

export type ButtonVariant = 'primary' | 'lime' | 'outline' | 'ghost'

const variantClasses: Record<ButtonVariant, string> = {
  primary: 'bg-primary text-surface hover:bg-primary-hover',
  lime: 'bg-lime text-deep-end hover:bg-lime-hover focus-visible:outline-lime',
  outline: 'border border-border-strong bg-surface text-ink hover:border-ink-subtle',
  ghost: 'text-primary hover:bg-primary-soft',
}

const baseClasses =
  'inline-flex min-h-13 items-center justify-center gap-2 rounded-control px-6 text-button transition-[background-color,border-color,scale] duration-(--duration-fast) ease-soft active:scale-97 disabled:pointer-events-none disabled:opacity-60'

// Shared by Button and ButtonLink so a link styled as a button looks identical.
export function buttonClasses(variant: ButtonVariant, className?: string): string {
  return cn(baseClasses, variantClasses[variant], className)
}
