import { adminCopy } from '@/data/es-AR/admin'
import { staticPlanTeaser } from '@/data/es-AR/plans'
import type { AdminMemberSummary, PlanCode } from '@/services/api-types'
import { ApiError } from '@/services/http'

export function planLabel(code: PlanCode | null): string {
  return staticPlanTeaser.find((plan) => plan.code === code)?.displayName ?? adminCopy.noPlan
}

// The Mercado Pago subscription status, or none.
export function subscriptionLabel(member: Pick<AdminMemberSummary, 'subscriptionStatus'>) {
  return adminCopy.statuses[member.subscriptionStatus ?? 'NONE']
}

export function adminErrorMessage(error: unknown): string {
  const errors = adminCopy.errors
  if (!(error instanceof ApiError)) return errors.default
  if (error.code === 'member_not_found' || error.status === 404) return errors.member_not_found
  if (error.code === 'concurrent_update') return errors.concurrent_update
  if (error.code === 'cannot_revoke_own_admin') return errors.cannot_revoke_own_admin
  if (error.status === 429) return errors.rate_limited
  return errors.default
}
