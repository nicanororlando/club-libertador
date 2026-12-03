import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { promotionCopy } from '@/data/es-AR/promotion'
import { ApiError } from '@/services/http'

const catalogMessages: Partial<Record<string, string>> = adminCatalogCopy.errors
// The photo errors read the same for the owner and the admins.
const imageMessages: Partial<Record<string, string>> = {
  invalid_image: promotionCopy.errors.invalid_image,
  upload_ticket_not_found: promotionCopy.errors.upload_ticket_not_found,
  image_storage_unavailable: promotionCopy.errors.image_storage_unavailable,
  network_error: promotionCopy.errors.network_error,
}

// What went wrong moderating a business or a promotion, in the admin's words.
export function adminCatalogErrorMessage(error: unknown): string {
  const errors = adminCatalogCopy.errors
  if (!(error instanceof ApiError)) return errors.default
  const message = catalogMessages[error.code] ?? imageMessages[error.code]
  if (message) return message
  if (error.status === 400) return promotionCopy.form.validation
  if (error.status === 413) return promotionCopy.errors.payload_too_large
  if (error.status === 429) return errors.rate_limited
  return errors.default
}
