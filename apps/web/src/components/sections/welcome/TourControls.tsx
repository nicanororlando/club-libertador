import { ChevronLeft, ChevronRight, Pause, Play } from 'lucide-react'
import type { RefObject } from 'react'

import { welcomeCopy } from '@/data/es-AR/welcome'
import { cn } from '@/lib/cn'

const copy = welcomeCopy.tour

const controlClasses =
  'inline-flex min-h-11 min-w-11 touch-manipulation items-center justify-center gap-2 rounded-control border border-border-strong bg-surface text-ink transition-colors duration-(--duration-fast) ease-soft hover:border-ink-subtle disabled:opacity-60'

interface TourControlsProps {
  playing: boolean
  onToggle: () => void
  onPrevious: () => void
  onNext: () => void
  atStart: boolean
  atEnd: boolean
  toggleRef: RefObject<HTMLButtonElement | null>
  previousRef: RefObject<HTMLButtonElement | null>
  nextRef: RefObject<HTMLButtonElement | null>
}

// Pause/Play first (its visible label changes, so no aria-pressed), then Previous and Next.
export function TourControls({
  playing,
  onToggle,
  onPrevious,
  onNext,
  atStart,
  atEnd,
  toggleRef,
  previousRef,
  nextRef,
}: TourControlsProps) {
  const ToggleIcon = playing ? Pause : Play
  return (
    <div className="flex items-center gap-2">
      <button
        ref={toggleRef}
        type="button"
        onClick={onToggle}
        className={cn(controlClasses, 'px-4')}
      >
        <ToggleIcon aria-hidden="true" className="size-4" />
        {playing ? copy.pause : copy.play}
      </button>
      <button
        ref={previousRef}
        type="button"
        aria-label={copy.previous}
        disabled={atStart}
        onClick={onPrevious}
        className={controlClasses}
      >
        <ChevronLeft aria-hidden="true" className="size-5" />
      </button>
      <button
        ref={nextRef}
        type="button"
        aria-label={copy.next}
        disabled={atEnd}
        onClick={onNext}
        className={controlClasses}
      >
        <ChevronRight aria-hidden="true" className="size-5" />
      </button>
    </div>
  )
}

interface TourMarkersProps {
  titles: readonly string[]
  current: number
  // Whether the current step's bar fills over the interval (otherwise it shows full).
  timed: boolean
  onSelect: (index: number) => void
}

function fillClasses(index: number, current: number, timed: boolean): string {
  if (index > current) return 'scale-x-0'
  return index === current && timed ? 'welcome-progress' : ''
}

// The step indicators: one button per step. The current one is marked by aria-current, its
// underlined label (a shape, not only a color) and its bar, which fills until the next step.
export function TourMarkers({ titles, current, timed, onSelect }: TourMarkersProps) {
  return (
    <nav aria-label={copy.markersLabel}>
      <ol className="grid grid-cols-4 gap-2 md:gap-4">
        {titles.map((title, index) => (
          <li key={title}>
            <button
              type="button"
              aria-current={index === current ? 'step' : undefined}
              onClick={() => onSelect(index)}
              className="group flex min-h-11 w-full touch-manipulation flex-col gap-2 pt-2 text-left text-ink-muted aria-[current=step]:text-ink"
            >
              <span
                aria-hidden="true"
                className="relative block h-1 w-full overflow-hidden rounded-chip bg-border-strong"
              >
                <span
                  key={index === current ? `current-${current}` : 'other'}
                  className={cn('absolute inset-0 bg-primary', fillClasses(index, current, timed))}
                />
              </span>
              <span className="font-medium decoration-2 underline-offset-4 group-aria-[current=step]:underline">
                <span className="sr-only">{copy.markerPrefix}</span> {index + 1}{' '}
                <span className="sr-only md:not-sr-only">{title}</span>
              </span>
            </button>
          </li>
        ))}
      </ol>
    </nav>
  )
}
