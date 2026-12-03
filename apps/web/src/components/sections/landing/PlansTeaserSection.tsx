import { PageLoading } from '@/components/layout/PageLoading'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { Section } from '@/components/ui/Section'
import { landing } from '@/data/es-AR/landing'
import { plansCopy, staticPlanTeaser } from '@/data/es-AR/plans'
import { paths } from '@/data/paths'
import { sectionIds } from '@/data/sectionIds'
import type { PlanTeaserItem } from '@/data/types'
import { usePlans } from '@/hooks/usePlans'
import { formatPrice } from '@/lib/format'

function PlanTeaserList({ plans }: { plans: readonly PlanTeaserItem[] }) {
  return (
    <ul className="grid reveal-up gap-6 self-stretch md:grid-cols-3">
      {plans.map((plan) => (
        <Card as="li" key={plan.code} className="flex flex-col gap-2">
          <Heading level={4} as="h3">
            {plan.displayName}
          </Heading>
          <p className="text-ink-muted">{landing.plansTeaser.audiences[plan.code]}</p>
          <p className="mt-auto pt-2">
            <span className="text-subtitle">{formatPrice(plan.priceArs)}</span>{' '}
            <span className="text-ink-subtle">{plansCopy.perMonth}</span>
          </p>
        </Card>
      ))}
    </ul>
  )
}

// Live plans from the API (the single source of prices).
function LivePlanTeaser() {
  const plans = usePlans()
  if (plans.isPending) return <PageLoading label={plansCopy.loading} />
  if (plans.isError) {
    return (
      <LoadError
        message={plansCopy.error}
        retryLabel={plansCopy.retry}
        onRetry={() => void plans.refetch()}
      />
    )
  }
  return <PlanTeaserList plans={plans.data} />
}

export function PlansTeaserSection({ prelaunch }: { prelaunch: boolean }) {
  const { plansTeaser } = landing
  return (
    <Section tone="subtle" aria-labelledby={sectionIds.plansTeaser}>
      <Heading level={2} id={sectionIds.plansTeaser}>
        {plansTeaser.title}
      </Heading>
      <p className="mt-4 max-w-2xl text-lead text-ink-muted">{plansTeaser.lead}</p>
      <div className="mt-10 flex flex-col items-start gap-8">
        {prelaunch ? <PlanTeaserList plans={staticPlanTeaser} /> : <LivePlanTeaser />}
        {!prelaunch && <ButtonLink to={paths.plans}>{plansTeaser.action}</ButtonLink>}
      </div>
    </Section>
  )
}
