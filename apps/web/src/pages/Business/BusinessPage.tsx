import { useLocation } from 'react-router'

import { PageLoading } from '@/components/layout/PageLoading'
import { BusinessAnalyticsSection } from '@/components/sections/analytics/BusinessAnalyticsSection'
import { BusinessSummary } from '@/components/sections/business/BusinessSummary'
import { useMyBusiness } from '@/components/sections/business/useBusiness'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { Section } from '@/components/ui/Section'
import { businessCopy as copy } from '@/data/es-AR/business'
import { paths } from '@/data/paths'
import { hasBusinessPlan } from '@/features/session/access'
import { useViewer } from '@/features/session/useViewer'
import { cn } from '@/lib/cn'
import type { MeResponse } from '@/services/api-types'

interface CallToActionProps {
  title: string
  description: string
  action: string
  to: string
}

// Explains what to do next: get a business plan, or register the business.
function CallToAction({ title, description, action, to }: CallToActionProps) {
  return (
    <Card className="flex flex-col items-start gap-4">
      <Heading level={4} as="h2">
        {title}
      </Heading>
      <p className="text-ink-muted">{description}</p>
      <ButtonLink to={to}>{action}</ButtonLink>
    </Card>
  )
}

function BusinessContent({ me }: { me: MeResponse }) {
  const planIncludesBusiness = hasBusinessPlan(me)
  // GET /businesses/me needs a verified email; an owner whose plan lapsed still sees why the
  // business is hidden.
  const business = useMyBusiness(me.emailVerified)

  if (!me.emailVerified) return <CallToAction {...copy.noPlan} to={paths.plans} />
  if (business.isPending) return <PageLoading label={copy.loading} />
  if (business.isError) {
    return (
      <LoadError
        message={copy.loadError}
        retryLabel={copy.retry}
        onRetry={() => void business.refetch()}
      />
    )
  }
  if (business.data) {
    return (
      <>
        <BusinessSummary business={business.data} canEdit={planIncludesBusiness} />
        {planIncludesBusiness && <BusinessAnalyticsSection />}
      </>
    )
  }
  return planIncludesBusiness ? (
    <CallToAction {...copy.registerCta} to={paths.businessRegister} />
  ) : (
    <CallToAction {...copy.noPlan} to={paths.plans} />
  )
}

function noticeFrom(state: unknown): string {
  const notice = (state as { notice?: unknown } | null)?.notice
  return typeof notice === 'string' ? notice : ''
}

export default function BusinessPage() {
  const viewer = useViewer()
  const notice = noticeFrom(useLocation().state)
  // The `session` guard renders this page only for a resolved member.
  if (viewer.kind !== 'member') return null
  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <div className="flex max-w-3xl flex-col gap-6">
          <Heading level={2} as="h1">
            {copy.title}
          </Heading>
          {/* Stays mounted (as sr-only while empty) so the message is announced. */}
          <output className={cn('block text-lead text-primary', !notice && 'sr-only')}>
            {notice}
          </output>
          <BusinessContent me={viewer.me} />
        </div>
      </Section>
    </>
  )
}
