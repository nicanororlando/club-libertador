import { promotionCopy } from '@/data/es-AR/promotion'
import { ApiError } from '@/services/http'

const errors: Partial<Record<string, string>> = promotionCopy.errors

// What went wrong saving the promotion or its photo, in the owner's words.
export function promotionErrorMessage(error: unknown): string {
  if (!(error instanceof ApiError)) return promotionCopy.errors.default
  const message = errors[error.code]
  if (message) return message
  if (error.status === 400) return promotionCopy.form.validation
  if (error.status === 413) return promotionCopy.errors.payload_too_large
  if (error.status === 429) return promotionCopy.errors.rate_limited
  if (error.code === 'subscription_required') return promotionCopy.errors.business_plan_required
  return promotionCopy.errors.default
}
