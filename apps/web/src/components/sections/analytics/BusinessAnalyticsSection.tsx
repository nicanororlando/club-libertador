import { useQuery } from '@tanstack/react-query'
import { useId } from 'react'

import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { insightsCopy } from '@/data/es-AR/insights'
import { formatNumber } from '@/lib/format'
import type { BusinessAnalytics } from '@/services/api-types'
import { analyticsKeys, getMyBusinessAnalytics } from '@/services/redemptions'

import { DailyBars, DailyTable } from './DailyChart'

const copy = insightsCopy.analytics

function Figures({ analytics }: { analytics: BusinessAnalytics }) {
  const { redemptions, promotion } = analytics
  const figures = [
    { id: 'today', label: copy.today, value: formatNumber(redemptions.today) },
    { id: 'last7Days', label: copy.last7Days, value: formatNumber(redemptions.last7Days) },
    { id: 'last30Days', label: copy.last30Days, value: formatNumber(redemptions.last30Days) },
    {
      id: 'views',
      label: copy.views,
      value: promotion ? formatNumber(promotion.viewCount) : copy.noPromotion,
    },
  ]
  return (
    <dl className="grid grid-cols-2 gap-4 md:grid-cols-4">
      {figures.map(({ id, label, value }) => (
        <Card key={id} className="flex flex-col gap-1 p-4">
          <dt className="text-ink-subtle">{label}</dt>
          <dd className="text-subtitle text-ink">{value}</dd>
        </Card>
      ))}
    </dl>
  )
}

function Daily({ analytics }: { analytics: BusinessAnalytics }) {
  const total = analytics.daily.reduce((sum, day) => sum + day.count, 0)
  return (
    <Card as="article" className="flex flex-col gap-4">
      <Heading level={4} as="h3">
        {copy.chartTitle}
      </Heading>
      <DailyBars daily={analytics.daily} label={copy.chartLabel(formatNumber(total))} />
      <details className="group">
        <summary className="min-h-11 cursor-pointer py-2 font-medium text-primary">
          {copy.showData}
        </summary>
        <DailyTable
          daily={analytics.daily}
          caption={copy.tableCaption}
          dayLabel={copy.day}
          countLabel={copy.count}
        />
      </details>
    </Card>
  )
}

function AnalyticsBody() {
  const analytics = useQuery({
    queryKey: analyticsKeys.mine,
    queryFn: ({ signal }) => getMyBusinessAnalytics(signal),
  })
  if (analytics.isPending) return <output className="text-ink-subtle">{copy.loading}</output>
  if (analytics.isError) {
    return (
      <LoadError
        message={copy.loadError}
        retryLabel={copy.retry}
        onRetry={() => void analytics.refetch()}
      />
    )
  }
  const { promotion, redemptions } = analytics.data
  return (
    <>
      <Figures analytics={analytics.data} />
      {promotion && (
        <p className="text-ink-muted">
          {copy.promotionTotal(promotion.title, formatNumber(redemptions.currentPromotionTotal))}
        </p>
      )}
      <Daily analytics={analytics.data} />
    </>
  )
}

// The owner's numbers on /comercio (spec 19): redemptions today, in 7 and 30 days, the promotion's
// views and a 30-day chart. Counts only; it fails on its own without hiding the business.
export function BusinessAnalyticsSection() {
  const headingId = useId()
  return (
    <section aria-labelledby={headingId} className="flex flex-col gap-4">
      <Heading level={4} as="h2" id={headingId}>
        {copy.title}
      </Heading>
      <AnalyticsBody />
    </section>
  )
}
