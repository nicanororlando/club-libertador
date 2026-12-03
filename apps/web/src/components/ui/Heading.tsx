import type { HTMLAttributes } from 'react'

import { cn } from '@/lib/cn'

export type HeadingLevel = 1 | 2 | 3 | 4

const levelClasses: Record<HeadingLevel, string> = {
  1: 'text-display',
  2: 'text-title',
  3: 'text-subtitle',
  4: 'text-card-title',
}

export interface HeadingProps extends HTMLAttributes<HTMLHeadingElement> {
  level: HeadingLevel
  // Renders another heading element while keeping the visual style of `level`.
  as?: `h${HeadingLevel}`
}

export function Heading({ level, as, className, ...props }: HeadingProps) {
  const Element = as ?? (`h${level}` as const)
  return <Element className={cn(levelClasses[level], className)} {...props} />
}
