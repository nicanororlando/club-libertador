import type { PreferencesRequest, PreferencesResponse } from './api-types'
import { apiRequest } from './http'

// The member's preferences (spec 20): theme, text size, favorite categories, notifications flag.
const path = '/api/v1/users/me/preferences'

export const preferencesKeys = {
  mine: ['members', 'preferences'] as const,
}

export async function getPreferences(signal?: AbortSignal): Promise<PreferencesResponse> {
  const { content } = await apiRequest<PreferencesResponse>(path, { signal })
  return content
}

// Replaces every preference at once (PUT); answers what the API stored.
export async function updatePreferences(body: PreferencesRequest): Promise<PreferencesResponse> {
  const { content } = await apiRequest<PreferencesResponse>(path, { method: 'PUT', body })
  return content
}
