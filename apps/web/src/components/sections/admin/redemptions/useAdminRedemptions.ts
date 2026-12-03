import { keepPreviousData, useInfiniteQuery, useMutation } from '@tanstack/react-query'

import { insightsCopy } from '@/data/es-AR/insights'
import { dateInputValue, shiftDate } from '@/lib/dates'
import { saveFile } from '@/lib/saveFile'
import {
  exportAdminRedemptions,
  exportFilename,
  listAdminRedemptions,
  type AdminRedemptionsFilters,
} from '@/services/adminRedemptions'
import { ADMIN_REDEMPTIONS_LIMITS } from '@/services/api-types'
import { ApiError } from '@/services/http'

import { adminKeys } from '../adminKeys'

export const REDEMPTIONS_PAGE_SIZE = 50
const DAY_MS = 86_400_000

// The last 7 club days, today included.
export function defaultRedemptionFilters(now: number): AdminRedemptionsFilters {
  const to = dateInputValue(now)
  return { from: shiftDate(to, { days: -6 }), to, businessId: undefined }
}

// The API's rule: both dates, from ≤ to, at most 366 days (inclusive) apart.
export function isValidRange({ from, to }: AdminRedemptionsFilters): boolean {
  if (!from || !to) return false
  const days = (Date.parse(to) - Date.parse(from)) / DAY_MS
  return days >= 0 && days < ADMIN_REDEMPTIONS_LIMITS.rangeMaxDays
}

export function useAdminRedemptionList(filters: AdminRedemptionsFilters, enabled: boolean) {
  return useInfiniteQuery({
    queryKey: adminKeys.redemptionList(filters),
    queryFn: ({ pageParam, signal }) =>
      listAdminRedemptions({ ...filters, offset: pageParam, limit: REDEMPTIONS_PAGE_SIZE }, signal),
    initialPageParam: 0,
    getNextPageParam: (last) =>
      last.offset + last.limit < last.total ? last.offset + last.limit : undefined,
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useExportRedemptions() {
  return useMutation({
    mutationFn: async (filters: AdminRedemptionsFilters) => {
      const { blob, filename } = await exportAdminRedemptions(filters)
      saveFile(blob, filename ?? exportFilename(filters))
    },
  })
}

const exportErrors: Partial<Record<string, string>> = insightsCopy.admin.errors

export function exportErrorMessage(error: unknown): string {
  const { errors } = insightsCopy.admin
  if (!(error instanceof ApiError)) return errors.default
  return exportErrors[error.code] ?? (error.status === 429 ? errors.rate_limited : errors.default)
}
