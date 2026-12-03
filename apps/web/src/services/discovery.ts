import type { PromotionDetail, PromotionSummary } from './api-types'
import { apiRequest } from './http'

// Promotion discovery (spec 15): visible promotions for entitled members (403
// subscription_required otherwise).
const base = '/api/v1/promotions'

export interface PromotionFeedFilters {
  categoryId?: string
  q?: string
}

export interface PromotionFeedQuery extends PromotionFeedFilters {
  offset: number
  limit: number
}

export interface PromotionFeedPage {
  promotions: PromotionSummary[]
  offset: number
  limit: number
  total: number
}

export const discoveryKeys = {
  all: ['catalog', 'discovery'] as const,
  feed: (filters: PromotionFeedFilters) => ['catalog', 'discovery', 'feed', filters] as const,
  detail: (promotionId: string) => ['catalog', 'discovery', 'detail', promotionId] as const,
}

function searchParams({ categoryId, q, offset, limit }: PromotionFeedQuery): URLSearchParams {
  const params = new URLSearchParams({ offset: String(offset), limit: String(limit) })
  if (categoryId) params.set('categoryId', categoryId)
  if (q) params.set('q', q)
  return params
}

// Newest first, with the exact total for "Cargar más".
export async function listPromotions(
  query: PromotionFeedQuery,
  signal?: AbortSignal,
): Promise<PromotionFeedPage> {
  const { content, metadata } = await apiRequest<PromotionSummary[] | null>(
    `${base}?${searchParams(query)}`,
    { signal },
  )
  const promotions = content ?? []
  const pagination = metadata.pagination ?? {
    offset: query.offset,
    limit: query.limit,
    total: query.offset + promotions.length,
  }
  return { promotions, ...pagination }
}

// Each read counts a view (club-api); a hidden promotion answers 404 promotion_not_found.
export async function getPromotion(
  promotionId: string,
  signal?: AbortSignal,
): Promise<PromotionDetail> {
  const { content } = await apiRequest<PromotionDetail>(
    `${base}/${encodeURIComponent(promotionId)}`,
    { signal },
  )
  return content
}
