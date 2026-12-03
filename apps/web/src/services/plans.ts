import type { PlanResponse } from './api-types'
import { apiRequest } from './http'

// Public pricing: anonymous, so visitors see it before signing in.
export async function getPlans(signal?: AbortSignal): Promise<PlanResponse[]> {
  const { content } = await apiRequest<PlanResponse[]>('/api/v1/plans', { signal, auth: 'none' })
  return content
}
