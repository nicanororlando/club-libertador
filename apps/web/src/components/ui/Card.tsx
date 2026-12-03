import type { HTMLAttributes } from 'react'

import { cn } from '@/lib/cn'

export interface CardProps extends HTMLAttributes<HTMLElement> {
  as?: 'div' | 'article' | 'li'
  interactive?: boolean
}

export function Card({ as: Element = 'div', interactive = false, className, ...props }: CardProps) {
  return (
    <Element
      className={cn(
        'rounded-card border border-border bg-surface p-6 shadow-card',
        interactive &&
          'transition-shadow duration-(--duration-base) ease-soft hover:shadow-card-hover',
        className,
      )}
      {...props}
    />
  )
}
