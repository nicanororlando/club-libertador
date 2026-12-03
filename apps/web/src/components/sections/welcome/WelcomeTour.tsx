import { useId, useRef, useState, type ReactNode } from 'react'

import { Heading } from '@/components/ui/Heading'
import { StepNumber } from '@/components/ui/StepNumber'
import { welcomeCopy } from '@/data/es-AR/welcome'

import { TourControls, TourMarkers } from './TourControls'
import { useAutoAdvance } from './useAutoAdvance'
import { useSnapCarousel, type NavigationSource } from './useSnapCarousel'
import { useTourPlayback } from './useTourPlayback'

const copy = welcomeCopy.tour

// Time on each step while the tour plays; the welcome-progress utility fills its bar in the same 6 s.
export const ADVANCE_INTERVAL_MS = 6000

export interface TourStep {
  id: string
  title: string
  description: string
  // The step's example screen; `live` while the tour plays on this step.
  illustration: (live: boolean) => ReactNode
}

// "Cómo funciona" as a carousel of steps: a native scroll-snap track (swipe on phones) with
// Pause/Play, Previous/Next and one marker per step. It advances every 6 s unless paused,
// with reduced motion, hidden, hovered or focused.
export function WelcomeTour({ steps }: { steps: readonly TourStep[] }) {
  const headingId = useId()
  const toggleRef = useRef<HTMLButtonElement>(null)
  const previousRef = useRef<HTMLButtonElement>(null)
  const nextRef = useRef<HTMLButtonElement>(null)
  const [announcement, setAnnouncement] = useState('')
  const count = steps.length
  const playback = useTourPlayback({ count, toggleRef })
  const carousel = useSnapCarousel({
    onSettle: (index: number, source: NavigationSource) => {
      const step = steps[index]
      if (source === 'user' && step) setAnnouncement(copy.status(index + 1, count, step.title))
    },
    onUserScroll: playback.stop,
  })
  const { index } = carousel
  useAutoAdvance(playback.running, index, ADVANCE_INTERVAL_MS, () =>
    carousel.goTo((index + 1) % count, 'auto'),
  )

  const navigate = (target: number) => {
    playback.stop()
    carousel.goTo(target, 'user')
    // A control that becomes disabled would drop the focus: hand it to the opposite one.
    if (target === 0 && document.activeElement === previousRef.current) nextRef.current?.focus()
    if (target === count - 1 && document.activeElement === nextRef.current) {
      previousRef.current?.focus()
    }
  }

  return (
    <section
      aria-labelledby={headingId}
      aria-roledescription={copy.roleDescription}
      data-motion={playback.running ? 'running' : 'paused'}
      className="flex flex-col gap-6"
      {...playback.focusHandlers}
    >
      <div className="flex flex-wrap items-center justify-between gap-4">
        <Heading level={3} as="h2" id={headingId}>
          {copy.title}
        </Heading>
        <TourControls
          playing={playback.playing}
          onToggle={playback.toggle}
          onPrevious={() => navigate(Math.max(0, carousel.target() - 1))}
          onNext={() => navigate(Math.min(count - 1, carousel.target() + 1))}
          atStart={index === 0}
          atEnd={index === count - 1}
          toggleRef={toggleRef}
          previousRef={previousRef}
          nextRef={nextRef}
        />
      </div>
      <TourMarkers
        titles={steps.map((step) => step.title)}
        current={index}
        timed={playback.playing}
        onSelect={navigate}
      />
      <div
        ref={carousel.trackRef}
        // A scrollable region must be reachable from the keyboard (axe scrollable-region-focusable).
        // oxlint-disable-next-line jsx-a11y/no-noninteractive-tabindex
        tabIndex={0}
        // oxlint-disable-next-line jsx-a11y/prefer-tag-over-role -- the carousel's slide container
        role="group"
        aria-label={copy.trackLabel}
        onPointerDown={carousel.release}
        onWheel={(event) => {
          if (Math.abs(event.deltaX) > Math.abs(event.deltaY)) carousel.release()
        }}
        className="relative flex touch-manipulation snap-x snap-mandatory scrollbar-hidden gap-6 overflow-x-auto overscroll-x-contain contain-inline-size focus-visible:outline-2 focus-visible:outline-offset-4 focus-visible:outline-primary motion-safe:scroll-smooth"
        {...playback.hoverHandlers}
      >
        {steps.map((step, position) => (
          <div
            key={step.id}
            // oxlint-disable-next-line jsx-a11y/prefer-tag-over-role -- a slide (carousel pattern)
            role="group"
            aria-roledescription={copy.slideRoleDescription}
            aria-label={copy.slideLabel(position + 1, count)}
            data-active={position === index}
            className="grid w-full shrink-0 basis-full snap-center grid-cols-1 content-start items-center gap-6 md:grid-cols-2 md:gap-10"
          >
            <div className="flex flex-col gap-3">
              <StepNumber index={position} />
              <Heading level={4} as="h3">
                {step.title}
              </Heading>
              <p className="text-lead text-ink-muted">{step.description}</p>
            </div>
            {step.illustration(playback.running && position === index)}
          </div>
        ))}
      </div>
      <output className="sr-only">{announcement}</output>
    </section>
  )
}
