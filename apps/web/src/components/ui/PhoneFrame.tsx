import { useId, type ReactNode } from 'react'

import { cn } from '@/lib/cn'

export type PhoneFrameTone = 'default' | 'onDark'

const bezelClasses: Record<PhoneFrameTone, string> = {
  default: 'border-border-strong',
  onDark: 'border-surface/25',
}

const captionClasses: Record<PhoneFrameTone, string> = {
  default: 'text-ink-subtle',
  onDark: 'text-primary-soft',
}

export type PhoneFrameSize = 'default' | 'compact'

// Fixed sizes (never wider than the page): the screen's content can change without moving
// anything around the phone, and a longer screen still grows it (large text).
const sizeClasses: Record<PhoneFrameSize, string> = {
  default: 'w-76 min-h-120',
  compact: 'w-68 min-h-96',
}

interface PhoneFrameProps {
  // Whose phone it is; the figure's caption.
  caption: string
  tone?: PhoneFrameTone
  size?: PhoneFrameSize
  className?: string
  children: ReactNode
}

// A phone drawn around an example screen, which fills it edge to edge.
export function PhoneFrame({
  caption,
  tone = 'default',
  size = 'default',
  className,
  children,
}: PhoneFrameProps) {
  const captionId = useId()
  return (
    <figure
      aria-labelledby={captionId}
      className={cn('flex max-w-full flex-col items-center gap-3', className)}
    >
      <div
        className={cn(
          'relative flex max-w-full grow flex-col overflow-hidden rounded-panel border-4 bg-surface shadow-card-hover',
          sizeClasses[size],
          bezelClasses[tone],
        )}
      >
        <span
          aria-hidden="true"
          className="absolute inset-x-0 top-2 z-10 mx-auto h-1.5 w-14 rounded-full bg-border-strong"
        />
        {children}
      </div>
      <figcaption
        id={captionId}
        className={cn('font-mono text-eyebrow uppercase', captionClasses[tone])}
      >
        {caption}
      </figcaption>
    </figure>
  )
}
