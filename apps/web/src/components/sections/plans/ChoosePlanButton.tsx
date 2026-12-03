import { billingErrorMessage } from '@/components/sections/membership/billingErrors'
import { isCurrentPlan } from '@/components/sections/membership/membershipState'
import { useStartCheckout } from '@/components/sections/membership/useSubscription'
import { Button } from '@/components/ui/Button'
import { plansCopy } from '@/data/es-AR/plans'
import { planChoicePath } from '@/data/paths'
import { useSession } from '@/features/session/sessionContext'
import { useViewer } from '@/features/session/useViewer'
import type { PlanResponse } from '@/services/api-types'

// Members go to pay with Mercado Pago (a plan change when they already have another plan).
function CheckoutButton({ plan }: { plan: PlanResponse }) {
  const viewer = useViewer()
  const checkout = useStartCheckout()
  const label = plansCopy.chooseLabel(plan.displayName)

  if (viewer.kind === 'member' && isCurrentPlan(viewer.me.subscription, plan.code)) {
    return (
      <Button variant="outline" disabled aria-label={`${label}: ${plansCopy.currentPlan}`}>
        {plansCopy.currentPlan}
      </Button>
    )
  }
  return (
    <div className="flex flex-col gap-3">
      <Button
        variant={plan.highlighted ? 'primary' : 'outline'}
        aria-label={label}
        disabled={viewer.kind !== 'member' || checkout.isPending}
        onClick={() => checkout.mutate(plan.code)}
      >
        {checkout.isPending ? plansCopy.checkoutPending : plansCopy.choose}
      </Button>
      {checkout.isError && (
        <p role="alert" className="text-error">
          {billingErrorMessage(checkout.error)}
        </p>
      )}
    </div>
  )
}

// Visitors sign in and come back to the plan they chose.
export function ChoosePlanButton({ plan }: { plan: PlanResponse }) {
  const { status, signIn } = useSession()

  if (status === 'authenticated') return <CheckoutButton plan={plan} />
  return (
    <Button
      variant={plan.highlighted ? 'primary' : 'outline'}
      aria-label={plansCopy.chooseLabel(plan.displayName)}
      disabled={status === 'loading'}
      onClick={() => void signIn(planChoicePath(plan.code))}
    >
      {plansCopy.choose}
    </Button>
  )
}
