import { membershipCopy } from '@/data/es-AR/membership'
import { ApiError } from '@/services/http'

const errors = membershipCopy.errors

const messages: Partial<Record<string, string>> = {
  payments_unavailable: errors.payments_unavailable,
  subscription_active: errors.subscription_active,
  subscription_not_active: errors.subscription_not_active,
  subscription_not_paused: errors.subscription_not_paused,
  no_active_subscription: errors.no_active_subscription,
  email_not_verified: errors.email_not_verified,
}

export function billingErrorMessage(error: unknown): string {
  if (!(error instanceof ApiError)) return errors.default
  const message = messages[error.code]
  if (message) return message
  if (error.status === 503) return errors.payments_unavailable
  if (error.status === 429) return errors.rate_limited
  return errors.default
}
