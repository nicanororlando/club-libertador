import type { DevAuthTokenResponse, DevSignInRequest, DevSignUpRequest } from './api-types'
import { ApiError, apiRequest } from './http'

// The API's local identity provider (DEC-010, Development only). Every route is anonymous: the
// session lives in the host-only `__Host-club-dev-session` cookie and the access token in memory.
const base = '/api/dev-auth'

function isToken(value: unknown): value is DevAuthTokenResponse {
  if (typeof value !== 'object' || value === null) return false
  const token = value as Record<string, unknown>
  return typeof token.accessToken === 'string' && typeof token.expiresIn === 'number'
}

async function requestToken(path: string, body?: unknown, signal?: AbortSignal) {
  const { content: token } = await apiRequest<unknown>(`${base}${path}`, {
    method: 'POST',
    body,
    signal,
    auth: 'none',
  })
  if (!isToken(token)) throw new ApiError({ status: 200, code: 'invalid_response', errors: [] })
  return token
}

export function restoreDevSession(signal?: AbortSignal): Promise<DevAuthTokenResponse> {
  return requestToken('/session', undefined, signal)
}

export function devSignIn(body: DevSignInRequest): Promise<DevAuthTokenResponse> {
  return requestToken('/sign-in', body)
}

export function devSignUp(body: DevSignUpRequest): Promise<DevAuthTokenResponse> {
  return requestToken('/sign-up', body)
}

export async function devSignOut(): Promise<void> {
  await apiRequest(`${base}/sign-out`, { method: 'POST', auth: 'none' })
}
