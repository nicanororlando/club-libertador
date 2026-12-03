import type { DevCheckoutResult, DevPreapprovalResponse } from './api-types'
import { apiRequest } from './http'

// The local fake Mercado Pago checkout (DEC-010, Development only). Only the member who started the
// checkout reaches it, so every call sends the access token.
const base = '/api/dev/mercado-pago/preapprovals'

function preapprovalPath(preapprovalId: string): string {
  return `${base}/${encodeURIComponent(preapprovalId)}`
}

export async function getDevPreapproval(
  preapprovalId: string,
  signal?: AbortSignal,
): Promise<DevPreapprovalResponse> {
  const { content } = await apiRequest<DevPreapprovalResponse>(preapprovalPath(preapprovalId), {
    signal,
    auth: 'bearer',
  })
  return content
}

async function complete(preapprovalId: string, action: 'authorize' | 'reject') {
  const { content } = await apiRequest<DevCheckoutResult>(
    `${preapprovalPath(preapprovalId)}/${action}`,
    { method: 'POST', auth: 'bearer' },
  )
  return content
}

// Pays with the test card: runs the same processing as a verified Mercado Pago notification.
export function authorizeDevPreapproval(preapprovalId: string): Promise<DevCheckoutResult> {
  return complete(preapprovalId, 'authorize')
}

export function rejectDevPreapproval(preapprovalId: string): Promise<DevCheckoutResult> {
  return complete(preapprovalId, 'reject')
}
