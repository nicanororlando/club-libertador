import { useId } from 'react'

import { Badge } from '@/components/ui/Badge'
import { Heading } from '@/components/ui/Heading'
import { credentialCopy as copy } from '@/data/es-AR/credential'
import { staticPlanTeaser } from '@/data/es-AR/plans'
import { usePrefersReducedMotion } from '@/hooks/usePrefersReducedMotion'
import { cn } from '@/lib/cn'
import { formatTime } from '@/lib/format'
import type { PlanCode } from '@/services/api-types'

import { QrCode } from './QrCode'
import type { LiveCredentialData } from './useLiveCredential'

// The ring turns every 4 s; with reduced motion a bar ticks through the same 4 s instead.
const TICKS = 4

function planLabel(plan: PlanCode | null): string {
  const name = staticPlanTeaser.find((item) => item.code === plan)?.displayName
  return name ? copy.plan(name) : copy.noPlan
}

function TickingBar({ now }: { now: number }) {
  const tick = Math.floor(now / 1000) % TICKS
  return (
    <div aria-hidden="true" className="flex w-full gap-1">
      {Array.from({ length: TICKS }, (_, index) => (
        <span
          key={index}
          data-active={index <= tick}
          className="h-2 flex-1 rounded-chip bg-surface-muted data-[active=true]:bg-primary"
        />
      ))}
    </div>
  )
}

interface CredentialViewProps {
  credential: LiveCredentialData
  now: number
  refreshIn: number
  reconnecting: boolean
}

// What the member shows at the counter: the QR in its live ring, the two words, their name and
// plan, a ticking clock and the countdown to the next credential.
export function CredentialView({ credential, now, refreshIn, reconnecting }: CredentialViewProps) {
  const reducedMotion = usePrefersReducedMotion()
  const countdownId = useId()
  const words = credential.words.join(' ')
  const total = credential.refreshAfterSeconds

  return (
    <div className="flex flex-col items-center gap-6 text-center">
      <div className="flex flex-col items-center gap-2">
        <Heading level={4} as="h2" className="break-words">
          {credential.memberDisplayName}
        </Heading>
        <Badge tone="teal">{planLabel(credential.plan)}</Badge>
      </div>
      <figure className="flex flex-col items-center gap-3">
        <div className="credential-ring rounded-panel p-3">
          <div className="rounded-card bg-surface p-2">
            <QrCode value={credential.qrUrl} label={copy.qrLabel(words)} className="size-72" />
          </div>
        </div>
        <figcaption className="sr-only">{copy.liveness}</figcaption>
        {reducedMotion && <TickingBar now={now} />}
      </figure>
      <div className="flex flex-col gap-1">
        <p className="font-mono text-eyebrow text-ink-subtle uppercase">{copy.wordsLabel}</p>
        <p className="text-title break-words text-ink">{words}</p>
        <p className="text-ink-muted">{copy.wordsHint}</p>
      </div>
      <p className="font-mono text-subtitle text-ink tabular-nums">
        <span className="sr-only">{copy.clockLabel}: </span>
        {formatTime(now)}
      </p>
      <div className="flex w-full flex-col gap-2">
        <label htmlFor={countdownId} className="text-ink-muted">
          {copy.countdownValue(refreshIn)}
        </label>
        <progress
          id={countdownId}
          max={total}
          value={total - refreshIn}
          className="w-full accent-primary"
        />
      </div>
      {/* Stays mounted (as sr-only while empty) so the message is announced. */}
      <output className={cn('block text-ink-muted', !reconnecting && 'sr-only')}>
        {reconnecting ? copy.reconnecting : ''}
      </output>
      <p className="text-ink-subtle">{copy.brightness}</p>
    </div>
  )
}
