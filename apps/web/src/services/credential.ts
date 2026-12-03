import type { CredentialResponse } from './api-types'
import { apiRequest } from './http'

// The live credential (spec 17): entitled members only (403 subscription_required otherwise);
// 12 per minute per member; 503 credential_unavailable when no word pair could be allocated.
export const credentialKeys = {
  current: ['redemption', 'credential'] as const,
}

// Issues a new credential: a signed single-use QR link and two words, valid 45 s.
export async function issueCredential(signal?: AbortSignal): Promise<CredentialResponse> {
  const { content } = await apiRequest<CredentialResponse>('/api/v1/users/me/credential', {
    method: 'POST',
    signal,
  })
  return content
}
