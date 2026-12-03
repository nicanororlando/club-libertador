import type { AdminPromotionResponse, PromotionStatus } from '@/services/api-types'

// The status a promotion shows: an active one past its expiry is already ended (the daily end job
// may not have run yet), as the API's status filter treats it.
export function shownStatus(promotion: AdminPromotionResponse, now: number): PromotionStatus {
  if (promotion.status === 'ACTIVE' && Date.parse(promotion.expiresAt) <= now) return 'ENDED'
  return promotion.status
}

// Only a current promotion can be edited or get a new photo (409 promotion_not_active).
export function canEdit(promotion: AdminPromotionResponse, now: number): boolean {
  return shownStatus(promotion, now) === 'ACTIVE'
}

export function canDelete(promotion: AdminPromotionResponse): boolean {
  return promotion.status !== 'DELETED'
}
