import type { BusinessAnalytics, RedemptionRequest, RedemptionResult } from './api-types'
import { apiRequest } from './http'

// Verifies a scanned QR token or two typed words on a paired counter device (spec 18) and records
// the redemption. Never retried: the credential is single use.
export async function redeem(body: RedemptionRequest): Promise<RedemptionResult> {
  const { content } = await apiRequest<RedemptionResult>('/api/v1/redemptions', {
    method: 'POST',
    body,
    auth: 'device',
  })
  return content
}

export const analyticsKeys = {
  mine: ['redemption', 'analytics', 'mine'] as const,
}

// The owner's views and redemption counts (spec 19); counts only, never who redeemed.
export async function getMyBusinessAnalytics(signal?: AbortSignal): Promise<BusinessAnalytics> {
  const { content } = await apiRequest<BusinessAnalytics>('/api/v1/businesses/me/analytics', {
    signal,
  })
  return content
}
