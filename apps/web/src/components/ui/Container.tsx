import type { HTMLAttributes } from 'react'

import { cn } from '@/lib/cn'

export type ContainerSize = 'site' | 'wide'

const sizeClasses: Record<ContainerSize, string> = {
  site: 'max-w-site',
  wide: 'max-w-wide',
}

export interface ContainerProps extends HTMLAttributes<HTMLDivElement> {
  size?: ContainerSize
}

export function Container({ size = 'site', className, ...props }: ContainerProps) {
  return (
    <div className={cn('mx-auto w-full px-6 lg:px-10', sizeClasses[size], className)} {...props} />
  )
}
