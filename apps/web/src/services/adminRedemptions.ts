import { listPage, type Page } from './adminCatalog'
import type { AdminRedemptionResponse, RedemptionStatsResponse } from './api-types'
import { apiDownload, apiRequest, type DownloadedFile } from './http'

// The admin redemption report (spec 19): every route needs an admin with MFA (403 otherwise).
const base = '/api/v1/admin/redemptions'

export interface AdminRedemptionsFilters {
  // Business days (YYYY-MM-DD, Buenos Aires), inclusive.
  from: string
  to: string
  businessId?: string
}

export interface AdminRedemptionsQuery extends AdminRedemptionsFilters {
  offset: number
  limit: number
}

export function exportFilename({ from, to }: AdminRedemptionsFilters): string {
  return `canjes-${from}-${to}.csv`
}

export function listAdminRedemptions(
  { from, to, businessId, offset, limit }: AdminRedemptionsQuery,
  signal?: AbortSignal,
): Promise<Page<AdminRedemptionResponse>> {
  return listPage(base, { from, to, businessId, offset, limit }, signal)
}

// The filtered redemptions as CSV (UTF-8 with BOM, ';' for Spanish Excel), at most 10,000 rows
// (400 export_too_large otherwise).
export function exportAdminRedemptions({
  from,
  to,
  businessId,
}: AdminRedemptionsFilters): Promise<DownloadedFile> {
  const params = new URLSearchParams({ from, to })
  if (businessId) params.set('businessId', businessId)
  return apiDownload(`${base}/export?${params}`)
}

export async function getRedemptionStats(signal?: AbortSignal): Promise<RedemptionStatsResponse> {
  const { content } = await apiRequest<RedemptionStatsResponse>('/api/v1/admin/stats/redemptions', {
    signal,
  })
  return content
}
