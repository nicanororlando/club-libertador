import { Badge } from '@/components/ui/Badge'
import { ExampleQr } from '@/components/ui/ExampleQr'
import { landing } from '@/data/es-AR/landing'
import { cn } from '@/lib/cn'

const copy = landing.demo

interface ExampleCredentialScreenProps {
  words: string
  // Which example credential it is: another QR drawing each time it renews.
  variant?: number
  // A used credential: dimmed, with the note that it can't be used again.
  used?: boolean
  // The line under the words; the hero's credential has none.
  showNote?: boolean
}

// An example of the member's credential (the QR drawing inside its ring and the two words), as a
// phone screen. An ancestor's data-ring says whether the ring stays still or turns once.
export function ExampleCredentialScreen({
  words,
  variant = 0,
  used = false,
  showNote = false,
}: ExampleCredentialScreenProps) {
  return (
    <div className="flex grow flex-col items-center justify-center gap-3 p-5 text-center">
      <Badge tone="lime">{copy.example}</Badge>
      <div key={variant} className={cn('credential-ring rounded-card p-2', used && 'opacity-40')}>
        <div data-theme="light" className="rounded-control bg-surface p-1.5">
          <ExampleQr variant={variant} className="size-32" />
        </div>
      </div>
      <p className="sr-only">{copy.member.qrLabel}</p>
      <div>
        <p className="font-mono text-eyebrow text-ink-subtle uppercase">{copy.member.wordsLabel}</p>
        <p className="text-subtitle text-ink">{words}</p>
      </div>
      {showNote && <p className="text-ink-muted">{used ? copy.member.used : copy.member.hint}</p>}
    </div>
  )
}
