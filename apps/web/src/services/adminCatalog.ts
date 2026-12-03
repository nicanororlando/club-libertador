import type {
  AdminBusinessResponse,
  AdminPromotionCreateRequest,
  AdminPromotionResponse,
  BusinessRequest,
  BusinessStatus,
  CatalogStatsResponse,
  PromotionRequest,
  PromotionStatus,
  SuspendBusinessRequest,
} from './api-types'
import { apiRequest } from './http'
import { publishPromotionImage, type ImageUploadOptions } from './promotions'

// Catalog moderation (spec 16): every route needs an admin with MFA (403 otherwise).
const businessesBase = '/api/v1/admin/businesses'
const promotionsBase = '/api/v1/admin/promotions'

export type AdminBusinessesSort = 'createdAt' | '-createdAt' | 'name' | '-name'

export interface Page<Item> {
  items: Item[]
  offset: number
  limit: number
  total: number
}

interface Paging {
  offset: number
  limit: number
}

export interface AdminBusinessesQuery extends Paging {
  q?: string
  status?: BusinessStatus
  sort?: AdminBusinessesSort
}

export interface AdminPromotionsQuery extends Paging {
  status?: PromotionStatus
  businessId?: string
}

function businessPath(businessId: string): string {
  return `${businessesBase}/${encodeURIComponent(businessId)}`
}

export function adminPromotionPath(promotionId: string): string {
  return `${promotionsBase}/${encodeURIComponent(promotionId)}`
}

function searchParams(query: Paging & Record<string, string | number | undefined>) {
  const params = new URLSearchParams()
  for (const [name, value] of Object.entries(query)) {
    if (value !== undefined && value !== '') params.set(name, String(value))
  }
  return params
}

// A page of an admin list (envelope pagination; shared by the admin services).
export async function listPage<Item>(
  path: string,
  query: Paging & Record<string, string | number | undefined>,
  signal?: AbortSignal,
): Promise<Page<Item>> {
  const { content, metadata } = await apiRequest<Item[] | null>(`${path}?${searchParams(query)}`, {
    signal,
  })
  const items = content ?? []
  const pagination = metadata.pagination ?? {
    offset: query.offset,
    limit: query.limit,
    total: query.offset + items.length,
  }
  return { items, ...pagination }
}

export function listAdminBusinesses(
  { q, status, sort, offset, limit }: AdminBusinessesQuery,
  signal?: AbortSignal,
): Promise<Page<AdminBusinessResponse>> {
  return listPage(businessesBase, { q, status, sort, offset, limit }, signal)
}

export async function getAdminBusiness(
  businessId: string,
  signal?: AbortSignal,
): Promise<AdminBusinessResponse> {
  const { content } = await apiRequest<AdminBusinessResponse>(businessPath(businessId), { signal })
  return content
}

export async function updateAdminBusiness(
  businessId: string,
  body: BusinessRequest,
): Promise<AdminBusinessResponse> {
  const { content } = await apiRequest<AdminBusinessResponse>(businessPath(businessId), {
    method: 'PUT',
    body,
  })
  return content
}

export async function suspendBusiness(
  businessId: string,
  reason: string,
): Promise<AdminBusinessResponse> {
  const body: SuspendBusinessRequest = { reason }
  const { content } = await apiRequest<AdminBusinessResponse>(
    `${businessPath(businessId)}/suspend`,
    { method: 'POST', body },
  )
  return content
}

export async function activateBusiness(businessId: string): Promise<AdminBusinessResponse> {
  const { content } = await apiRequest<AdminBusinessResponse>(
    `${businessPath(businessId)}/activate`,
    { method: 'POST' },
  )
  return content
}

export function listAdminPromotions(
  { status, businessId, offset, limit }: AdminPromotionsQuery,
  signal?: AbortSignal,
): Promise<Page<AdminPromotionResponse>> {
  return listPage(promotionsBase, { status, businessId, offset, limit }, signal)
}

export async function createAdminPromotion(
  body: AdminPromotionCreateRequest,
): Promise<AdminPromotionResponse> {
  const { content } = await apiRequest<AdminPromotionResponse>(promotionsBase, {
    method: 'POST',
    body,
  })
  return content
}

export async function updateAdminPromotion(
  promotionId: string,
  body: PromotionRequest,
): Promise<AdminPromotionResponse> {
  const { content } = await apiRequest<AdminPromotionResponse>(adminPromotionPath(promotionId), {
    method: 'PUT',
    body,
  })
  return content
}

export async function deleteAdminPromotion(promotionId: string): Promise<void> {
  await apiRequest(adminPromotionPath(promotionId), { method: 'DELETE' })
}

// The owner's image flow (ticket, direct upload, confirmation) on the admin routes.
export function publishAdminPromotionImage(
  promotionId: string,
  image: Blob,
  options: Omit<ImageUploadOptions, 'base'> = {},
): Promise<string> {
  return publishPromotionImage(image, { ...options, base: adminPromotionPath(promotionId) })
}

export async function getCatalogStats(signal?: AbortSignal): Promise<CatalogStatsResponse> {
  const { content } = await apiRequest<CatalogStatsResponse>('/api/v1/admin/stats/catalog', {
    signal,
  })
  return content
}
