import { PageLoading } from '@/components/layout/PageLoading'
import { LoadError } from '@/components/ui/LoadError'
import { plansCopy } from '@/data/es-AR/plans'
import { useViewer } from '@/features/session/useViewer'
import { usePlans } from '@/hooks/usePlans'

import { ChoosePlanButton } from './ChoosePlanButton'
import { PlanCard } from './PlanCard'

// Free months are offered to visitors and to members who haven't used their trial yet.
function useShowsFreeMonths(): boolean {
  const viewer = useViewer()
  if (viewer.kind === 'anonymous') return true
  return viewer.kind === 'member' && viewer.me.trialAvailable
}

export function PlanList() {
  const plans = usePlans()
  const showFreeMonths = useShowsFreeMonths()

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
  return (
    <ul className="grid gap-6 lg:grid-cols-3">
      {plans.data.map((plan) => (
        <PlanCard
          key={plan.code}
          plan={plan}
          showFreeMonths={showFreeMonths}
          action={<ChoosePlanButton plan={plan} />}
        />
      ))}
    </ul>
  )
}
