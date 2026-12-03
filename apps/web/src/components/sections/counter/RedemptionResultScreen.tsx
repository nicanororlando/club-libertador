import { CircleCheck, CircleX } from 'lucide-react'
import { useEffect, useId, useRef, type ReactNode } from 'react'

import { Button } from '@/components/ui/Button'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { paths } from '@/data/paths'
import { cn } from '@/lib/cn'
import { formatTime } from '@/lib/format'
import type { RedemptionResult } from '@/services/api-types'

import { isUnpaired, redemptionMessage } from './redemptionErrors'

const copy = redemptionCopy.result

export type RedemptionOutcome =
  { kind: 'success'; result: RedemptionResult } | { kind: 'failure'; error: unknown }

interface DoneProps {
  // Back to the counter's form; without it, the screen links to /mostrador.
  onDone?: () => void
}

const actionClasses = 'w-full max-w-xs'
const screenClasses =
  'flex min-h-dvh flex-col items-center justify-center gap-6 px-6 py-10 text-center text-surface'

function DoneAction({ label, onDone }: DoneProps & { label: string }) {
  if (onDone) {
    return (
      <Button variant="outline" onClick={onDone} className={actionClasses}>
        {label}
      </Button>
    )
  }
  return (
    <ButtonLink variant="outline" to={paths.counter} className={actionClasses}>
      {label}
    </ButtonLink>
  )
}

// A full-screen result whose heading takes the focus, so screen readers announce it at once. The
// green and red signals look the same in every theme (data-theme="light").
function ResultScreen({
  tone,
  title,
  children,
}: {
  tone: 'success' | 'failure'
  title: string
  children: ReactNode
}) {
  const headingId = useId()
  const headingRef = useRef<HTMLHeadingElement>(null)
  useEffect(() => headingRef.current?.focus(), [])
  const Icon = tone === 'success' ? CircleCheck : CircleX
  return (
    <section
      aria-labelledby={headingId}
      data-theme="light"
      className={cn(screenClasses, tone === 'success' ? 'bg-primary' : 'bg-error')}
    >
      <Icon aria-hidden="true" className="size-32" strokeWidth={1.75} />
      <h1
        id={headingId}
        ref={headingRef}
        tabIndex={-1}
        className="text-title break-words outline-none"
      >
        {title}
      </h1>
      {children}
    </section>
  )
}

function SuccessScreen({ result, onDone }: DoneProps & { result: RedemptionResult }) {
  useEffect(() => {
    if ('vibrate' in navigator) navigator.vibrate(100)
  }, [])
  return (
    <ResultScreen tone="success" title={copy.successTitle}>
      <dl className="flex flex-col gap-4">
        <div>
          <dt className="sr-only">{copy.member}</dt>
          <dd className="text-display break-words">{result.memberDisplayName}</dd>
        </div>
        <div>
          <dt className="sr-only">{copy.promotion}</dt>
          <dd className="text-subtitle break-words">{result.promotionTitle}</dd>
        </div>
      </dl>
      <p className="text-lead">{copy.time(formatTime(Date.parse(result.redeemedAt)))}</p>
      <DoneAction label={copy.done} onDone={onDone} />
    </ResultScreen>
  )
}

function FailureScreen({ error, onDone }: DoneProps & { error: unknown }) {
  const message = redemptionMessage(error)
  return (
    <ResultScreen tone="failure" title={message.title}>
      <p className="max-w-md text-lead">{message.description}</p>
      {isUnpaired(error) && (
        <ButtonLink variant="lime" to={paths.counterPairing} className={actionClasses}>
          {copy.pairDevice}
        </ButtonLink>
      )}
      <DoneAction label={copy.back} onDone={onDone} />
    </ResultScreen>
  )
}

// The counter's answer, full screen: big green with the member's name and the promotion, or big
// red with what happened (never member data).
export function RedemptionResultScreen({
  outcome,
  onDone,
}: DoneProps & { outcome: RedemptionOutcome }) {
  return outcome.kind === 'success' ? (
    <SuccessScreen result={outcome.result} onDone={onDone} />
  ) : (
    <FailureScreen error={outcome.error} onDone={onDone} />
  )
}

export function VerifyingScreen() {
  return (
    <output className="flex min-h-dvh items-center justify-center px-6 text-center text-subtitle text-ink-muted">
      {copy.verifying}
    </output>
  )
}
