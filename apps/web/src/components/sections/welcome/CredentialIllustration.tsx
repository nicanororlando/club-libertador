import { useEffect, useState } from 'react'

import { ExampleQr } from '@/components/ui/ExampleQr'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { useNow } from '@/hooks/useNow'
import { clock } from '@/lib/clock'
import { formatTime } from '@/lib/format'

import { IllustrationFrame } from './TourIllustrations'

const copy = welcomeCopy.tour.credential

// The example words change every 3 s while the tour plays, as a real credential renews.
const WORDS_INTERVAL_MS = 3000

function useCycle(length: number, enabled: boolean): number {
  const [index, setIndex] = useState(0)
  useEffect(() => {
    if (!enabled) return
    const timer = window.setInterval(
      () => setIndex((value) => (value + 1) % length),
      WORDS_INTERVAL_MS,
    )
    return () => window.clearInterval(timer)
  }, [enabled, length])
  return index
}

function TickingTime() {
  return <>{formatTime(useNow())}</>
}

function StillTime() {
  const [time] = useState(() => formatTime(clock.now()))
  return <>{time}</>
}

interface CredentialIllustrationProps {
  // Whether the words rotate and the clock ticks (the tour is playing and this step is current).
  live: boolean
}

// The live credential in miniature: the turning ring (credential-ring, still without motion or
// while paused), the QR-like drawing (ExampleQr), two example words and the clock.
export function CredentialIllustration({ live }: CredentialIllustrationProps) {
  const wordsIndex = useCycle(copy.words.length, live)
  return (
    <IllustrationFrame label={copy.illustration} className="items-center justify-center gap-2">
      <div className="credential-ring rounded-card p-2">
        <div data-theme="light" className="rounded-control bg-surface p-1.5">
          <ExampleQr className="size-28" />
        </div>
      </div>
      <p className="mt-2 font-mono text-eyebrow text-ink-subtle uppercase">{copy.wordsLabel}</p>
      <p className="text-subtitle whitespace-nowrap text-ink">{copy.words[wordsIndex]}</p>
      <p className="font-mono text-ink tabular-nums">{live ? <TickingTime /> : <StillTime />}</p>
    </IllustrationFrame>
  )
}
