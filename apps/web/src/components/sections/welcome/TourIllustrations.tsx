import { Check, CircleCheck, Search, Tag } from 'lucide-react'
import { useState, type ReactNode } from 'react'

import { Badge } from '@/components/ui/Badge'
import { staticPlanTeaser } from '@/data/es-AR/plans'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { clock } from '@/lib/clock'
import { cn } from '@/lib/cn'
import { formatList, formatTime } from '@/lib/format'

const copy = welcomeCopy.tour

interface FrameProps {
  label: string
  // Without the inner padding, for a screen that fills the frame.
  bare?: boolean
  className?: string
  children: ReactNode
}

// A fixed-size example screen (no layout shift between steps); screen readers get its
// description instead of the drawing.
export function IllustrationFrame({ label, bare = false, className, children }: FrameProps) {
  return (
    <div>
      <p className="sr-only">{label}</p>
      <div
        aria-hidden="true"
        className={cn(
          'relative flex h-96 w-full flex-col overflow-hidden rounded-card border border-border bg-surface-subtle',
          !bare && 'p-5',
          className,
        )}
      >
        <Badge tone="lime" className="absolute top-3 right-3 z-10">
          {copy.example}
        </Badge>
        {children}
      </div>
    </div>
  )
}

const planNames = staticPlanTeaser.map((plan) => copy.plan.planName(plan.displayName))

export function PlanIllustration({ trialAvailable }: { trialAvailable: boolean }) {
  return (
    <IllustrationFrame label={copy.plan.illustration(formatList(planNames), trialAvailable)}>
      <div className="mt-8 flex flex-col gap-3 welcome-stagger">
        {planNames.map((name, index) => (
          <div
            key={name}
            className={cn(
              'flex welcome-rise items-center gap-3 rounded-control border bg-surface px-4 py-3',
              index === 0 ? 'border-primary' : 'border-border',
            )}
          >
            <span className="flex size-6 items-center justify-center rounded-chip border border-border-strong text-primary">
              {index === 0 && <Check aria-hidden="true" className="size-4 welcome-pop" />}
            </span>
            <span className="font-medium text-ink">{name}</span>
          </div>
        ))}
      </div>
      {trialAvailable && (
        <Badge tone="primary" className="mt-auto welcome-pop self-start">
          {copy.plan.freeMonth}
        </Badge>
      )}
    </IllustrationFrame>
  )
}

const chipClasses = 'flex h-8 shrink-0 items-center rounded-chip border px-3 whitespace-nowrap'

function CategoryChips({ names }: { names: readonly string[] | null }) {
  if (!names) {
    return (
      <div className="mt-3 flex shrink-0 gap-2">
        {['w-16', 'w-24', 'w-20'].map((width) => (
          <span key={width} className={cn('h-8 rounded-chip bg-surface-muted', width)} />
        ))}
      </div>
    )
  }
  return (
    <div className="mt-3 flex shrink-0 gap-2 overflow-hidden">
      <span className={cn(chipClasses, 'border-primary bg-primary text-surface')}>
        {copy.discover.allCategories}
      </span>
      {names.slice(0, 3).map((name) => (
        <span key={name} className={cn(chipClasses, 'border-border-strong bg-surface text-ink')}>
          {name}
        </span>
      ))}
    </div>
  )
}

function ExampleCard({ category }: { category: string | undefined }) {
  return (
    <div className="flex welcome-rise flex-col overflow-hidden rounded-control border border-border bg-surface">
      <div className="flex h-16 items-center justify-center bg-primary-soft text-primary">
        <Tag aria-hidden="true" className="size-6" />
      </div>
      <div className="flex flex-col items-start gap-1 p-3">
        {category && <Badge tone="teal">{category}</Badge>}
        <span className="font-medium text-ink">{copy.discover.cardTitle}</span>
        <span className="text-ink-muted">{copy.discover.cardBusiness}</span>
      </div>
    </div>
  )
}

// The feed in miniature: the search, the real categories (or a placeholder while they load) and
// two example cards.
export function FeedIllustration({ categoryNames }: { categoryNames: readonly string[] | null }) {
  const label = categoryNames
    ? copy.discover.illustration(formatList(categoryNames.slice(0, 3)))
    : copy.discover.illustrationLoading
  return (
    <IllustrationFrame label={label}>
      <div className="mt-8 flex h-10 shrink-0 items-center gap-2 rounded-control border border-border-strong bg-surface px-3 text-ink-subtle">
        <Search aria-hidden="true" className="size-4" />
        <span>{copy.discover.search}</span>
      </div>
      <CategoryChips names={categoryNames} />
      <div className="mt-4 grid grid-cols-2 gap-3 welcome-stagger">
        <ExampleCard category={categoryNames?.[0]} />
        <ExampleCard category={categoryNames?.[1]} />
      </div>
    </IllustrationFrame>
  )
}

// The counter's green screen after a scan (as RedemptionResultScreen), the same in every theme.
export function ConfirmationIllustration({ memberName }: { memberName: string }) {
  const [time] = useState(() => formatTime(clock.now()))
  return (
    <IllustrationFrame label={copy.confirmation.illustration} bare>
      <div
        data-theme="light"
        className="flex h-full flex-col items-center justify-center gap-2 bg-primary px-6 text-center text-surface"
      >
        <CircleCheck aria-hidden="true" className="size-20 welcome-pop" strokeWidth={1.75} />
        <p className="text-subtitle">{copy.confirmation.successTitle}</p>
        <p className="text-card-title break-words">{memberName}</p>
        <p>{copy.confirmation.promotion}</p>
        <p className="text-surface-muted">{copy.confirmation.time(time)}</p>
      </div>
    </IllustrationFrame>
  )
}
