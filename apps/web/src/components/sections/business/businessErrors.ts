import { businessCopy } from '@/data/es-AR/business'
import { ApiError } from '@/services/http'

const errors = businessCopy.errors

const messages: Partial<Record<string, string>> = {
  business_already_registered: errors.business_already_registered,
  business_suspended: errors.business_suspended,
  business_not_found: errors.business_not_found,
  business_plan_required: errors.business_plan_required,
  subscription_required: errors.business_plan_required,
  concurrent_update: errors.concurrent_update,
}

export function businessErrorMessage(error: unknown): string {
  if (!(error instanceof ApiError)) return errors.default
  const message = messages[error.code]
  if (message) return message
  if (error.status === 400) return businessCopy.form.validation
  if (error.status === 429) return errors.rate_limited
  return errors.default
}
