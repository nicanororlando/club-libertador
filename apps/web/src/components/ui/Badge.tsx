import type { HTMLAttributes } from 'react'

import { cn } from '@/lib/cn'

export type BadgeTone = 'primary' | 'teal' | 'lime' | 'neutral'

const toneClasses: Record<BadgeTone, string> = {
  primary: 'bg-primary-soft text-primary',
  teal: 'bg-teal-soft text-teal',
  lime: 'bg-lime text-deep-end',
  neutral: 'bg-surface-muted text-ink-muted',
}

export interface BadgeProps extends HTMLAttributes<HTMLSpanElement> {
  tone?: BadgeTone
}

export function Badge({ tone = 'primary', className, ...props }: BadgeProps) {
  return (
    <span
      className={cn(
        'inline-flex items-center gap-1 rounded-chip px-2 py-1 text-badge',
        toneClasses[tone],
        className,
      )}
      {...props}
    />
  )
}
