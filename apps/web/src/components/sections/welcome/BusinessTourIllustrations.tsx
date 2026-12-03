import { Clock, Eye, ImageIcon, MapPin, ScanLine, Store, Ticket } from 'lucide-react'

import { Badge } from '@/components/ui/Badge'
import { ExampleQr } from '@/components/ui/ExampleQr'
import { welcomeCopy } from '@/data/es-AR/welcome'

import { IllustrationFrame } from './TourIllustrations'

const copy = welcomeCopy.tour.business

const rowClasses =
  'flex welcome-rise items-center gap-3 rounded-control border border-border bg-surface px-4 py-3 text-ink'

// The business profile in miniature: name, category, address and hours.
export function BusinessJoinIllustration() {
  return (
    <IllustrationFrame label={copy.join.illustration}>
      <div className="mt-8 flex flex-col gap-3 welcome-stagger">
        <div className={rowClasses}>
          <span className="flex size-10 items-center justify-center rounded-control bg-primary-soft text-primary">
            <Store aria-hidden="true" className="size-5" />
          </span>
          <span className="flex flex-col items-start gap-1">
            <span className="font-medium">{copy.join.name}</span>
            <Badge tone="teal">{copy.join.category}</Badge>
          </span>
        </div>
        <div className={rowClasses}>
          <MapPin aria-hidden="true" className="size-5 text-ink-subtle" />
          <span>{copy.join.address}</span>
        </div>
        <div className={rowClasses}>
          <Clock aria-hidden="true" className="size-5 text-ink-subtle" />
          <span>{copy.join.hours}</span>
        </div>
      </div>
    </IllustrationFrame>
  )
}

// The one active promotion, as members see it in their feed.
export function BusinessPublishIllustration() {
  return (
    <IllustrationFrame label={copy.publish.illustration}>
      <div className="mt-8 flex welcome-rise flex-col overflow-hidden rounded-control border border-border bg-surface">
        <div className="flex h-32 items-center justify-center bg-primary-soft text-primary">
          <ImageIcon aria-hidden="true" className="size-8" />
        </div>
        <div className="flex flex-col items-start gap-2 p-4">
          <span className="text-card-title text-ink">{copy.publish.promotion}</span>
          <span className="text-ink-muted">{copy.publish.business}</span>
        </div>
      </div>
      <Badge tone="primary" className="mt-auto welcome-pop self-start">
        {copy.publish.status}
      </Badge>
    </IllustrationFrame>
  )
}

const corner = 'absolute size-6 border-primary'

// The business's phone camera framing a member's QR (the turning ring stops with the tour, as in
// the member's credential step).
export function BusinessScanIllustration() {
  return (
    <IllustrationFrame label={copy.scan.illustration} className="items-center justify-center gap-4">
      <div className="relative p-5">
        <span className={`${corner} top-0 left-0 rounded-tl-control border-t-4 border-l-4`} />
        <span className={`${corner} top-0 right-0 rounded-tr-control border-t-4 border-r-4`} />
        <span className={`${corner} bottom-0 left-0 rounded-bl-control border-b-4 border-l-4`} />
        <span className={`${corner} right-0 bottom-0 rounded-br-control border-r-4 border-b-4`} />
        <div className="credential-ring rounded-card p-2">
          <div data-theme="light" className="rounded-control bg-surface p-1.5">
            <ExampleQr variant={2} className="size-28" />
          </div>
        </div>
      </div>
      <p className="flex items-center gap-2 text-ink-muted">
        <ScanLine aria-hidden="true" className="size-5 text-primary" />
        {copy.scan.hint}
      </p>
    </IllustrationFrame>
  )
}

// Example bar heights for the weekly redemptions (percent of the tallest).
const weeks = [40, 65, 55, 100]

function StatTile({
  icon: Icon,
  label,
  value,
}: {
  icon: typeof Eye
  label: string
  value: string
}) {
  return (
    <div className="flex welcome-rise flex-col gap-1 rounded-control border border-border bg-surface p-4">
      <span className="flex items-center gap-2 text-ink-muted">
        <Icon aria-hidden="true" className="size-4" />
        {label}
      </span>
      <span className="text-subtitle text-ink tabular-nums">{value}</span>
    </div>
  )
}

// Views and redemptions of the promotion, with a small weekly chart.
export function BusinessResultsIllustration() {
  return (
    <IllustrationFrame label={copy.results.illustration}>
      <p className="mt-8 text-ink-subtle">{copy.results.period}</p>
      <div className="mt-3 grid grid-cols-2 gap-3 welcome-stagger">
        <StatTile icon={Eye} label={copy.results.views} value={copy.results.viewsValue} />
        <StatTile
          icon={Ticket}
          label={copy.results.redemptions}
          value={copy.results.redemptionsValue}
        />
      </div>
      <div className="mt-auto flex h-24 items-end gap-3 rounded-control border border-border bg-surface p-3">
        {weeks.map((height) => (
          <span
            key={height}
            className="flex-1 origin-bottom welcome-rise rounded-chip bg-primary"
            style={{ height: `${height}%` }}
          />
        ))}
      </div>
    </IllustrationFrame>
  )
}
