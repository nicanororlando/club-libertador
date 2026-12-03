import { cn } from '@/lib/cn'

interface StepNumberProps {
  // Zero-based position in the steps.
  index: number
  className?: string
}

// A step's decorative number ("01"), as in "Cómo funciona"; the list or slide gives the position.
export function StepNumber({ index, className }: StepNumberProps) {
  return (
    <span aria-hidden="true" className={cn('font-mono text-eyebrow text-primary', className)}>
      {String(index + 1).padStart(2, '0')}
    </span>
  )
}
