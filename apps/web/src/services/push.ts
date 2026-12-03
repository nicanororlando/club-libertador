import type {
  PushPublicKeyResponse,
  PushSubscriptionRequest,
  PushSubscriptionResponse,
  PushUnsubscribeRequest,
} from './api-types'
import { ApiError, apiRequest } from './http'

// Web push (spec 20): the VAPID public key browsers subscribe with (anonymous; 503
// `push_unavailable` while push isn't configured) and this browser's subscription for the member.
const subscriptionsPath = '/api/v1/users/me/push-subscriptions'

export const pushKeys = {
  publicKey: ['notifications', 'push-public-key'] as const,
}

export async function getPushPublicKey(signal?: AbortSignal): Promise<string> {
  const { content } = await apiRequest<PushPublicKeyResponse>('/api/v1/push/public-key', {
    auth: 'none',
    signal,
  })
  return content.publicKey
}

export async function registerPushSubscription(
  body: PushSubscriptionRequest,
): Promise<PushSubscriptionResponse> {
  const { content } = await apiRequest<PushSubscriptionResponse>(subscriptionsPath, {
    method: 'POST',
    body,
  })
  return content
}

// A subscription the API no longer has (404) is already gone, which is what the caller wants.
export async function deletePushSubscription(endpoint: string): Promise<void> {
  const body: PushUnsubscribeRequest = { endpoint }
  try {
    await apiRequest(subscriptionsPath, { method: 'DELETE', body })
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return
    throw error
  }
}
