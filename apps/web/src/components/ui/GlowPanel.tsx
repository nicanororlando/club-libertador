import type { HTMLAttributes } from 'react'

import { cn } from '@/lib/cn'

// Hero and closing panel: dark-green gradient with a radial glow, dot grid and grain; the same in
// every theme (data-theme="light" keeps its light text and lime accents).
export function GlowPanel({ className, children, ...props }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div
      data-theme="light"
      className={cn(
        'relative isolate mx-3 overflow-hidden rounded-panel bg-glow-panel text-surface shadow-panel md:mx-0',
        className,
      )}
      {...props}
    >
      <div aria-hidden="true" className="pointer-events-none absolute inset-0 -z-10 bg-dot-grid" />
      <div aria-hidden="true" className="pointer-events-none absolute inset-0 -z-10 bg-grain" />
      {children}
    </div>
  )
}
