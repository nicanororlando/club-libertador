import { ApiError } from '@/services/http'

// The API answers 403 subscription_required to members without an active membership.
export function isSubscriptionRequired(error: unknown): boolean {
  return error instanceof ApiError && error.code === 'subscription_required'
}
