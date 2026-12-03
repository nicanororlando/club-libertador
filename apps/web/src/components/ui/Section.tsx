import type { HTMLAttributes } from 'react'

import { cn } from '@/lib/cn'

import { Container, type ContainerSize } from './Container'

export type SectionTone = 'default' | 'subtle' | 'muted'

const toneClasses: Record<SectionTone, string> = {
  default: 'bg-surface',
  subtle: 'bg-surface-subtle',
  muted: 'bg-surface-muted',
}

export interface SectionProps extends HTMLAttributes<HTMLElement> {
  tone?: SectionTone
  containerSize?: ContainerSize
}

export function Section({
  tone = 'default',
  containerSize = 'site',
  className,
  children,
  ...props
}: SectionProps) {
  return (
    <section className={cn('py-22 lg:py-30', toneClasses[tone], className)} {...props}>
      <Container size={containerSize}>{children}</Container>
    </section>
  )
}
