import { adminCategoriesCopy } from '@/data/es-AR/adminCategories'
import { ApiError } from '@/services/http'

const errors = adminCategoriesCopy.errors

const messages: Partial<Record<string, string>> = {
  category_in_use: errors.category_in_use,
  category_name_taken: errors.category_name_taken,
  category_not_found: errors.category_not_found,
  concurrent_update: errors.concurrent_update,
}

export function categoryErrorMessage(error: unknown): string {
  if (!(error instanceof ApiError)) return errors.default
  const message = messages[error.code]
  if (message) return message
  if (error.status === 404) return errors.category_not_found
  if (error.status === 400) return errors.validation
  if (error.status === 429) return errors.rate_limited
  return errors.default
}
