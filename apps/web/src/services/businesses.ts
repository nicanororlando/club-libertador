import type { BusinessRequest, BusinessResponse } from './api-types'
import { ApiError, apiRequest } from './http'

// The owner's business (spec 13): one per owner, only through the `me` routes.
const base = '/api/v1/businesses'
const mine = `${base}/me`

export const businessKeys = {
  mine: ['catalog', 'businesses', 'me'] as const,
}

// The owner's business, or null when they haven't registered one.
export async function getMyBusiness(signal?: AbortSignal): Promise<BusinessResponse | null> {
  try {
    const { content } = await apiRequest<BusinessResponse>(mine, { signal })
    return content
  } catch (error) {
    if (error instanceof ApiError && error.code === 'business_not_found') return null
    throw error
  }
}

export async function registerBusiness(body: BusinessRequest): Promise<BusinessResponse> {
  const { content } = await apiRequest<BusinessResponse>(base, { method: 'POST', body })
  return content
}

export async function updateMyBusiness(body: BusinessRequest): Promise<BusinessResponse> {
  const { content } = await apiRequest<BusinessResponse>(mine, { method: 'PUT', body })
  return content
}
