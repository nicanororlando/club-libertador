import type {
  CheckoutRequest,
  CheckoutResponse,
  PauseRequest,
  PaymentResponse,
  PlanCode,
  SubscriptionResponse,
} from './api-types'
import { apiRequest } from './http'

// Mercado Pago subscriptions (spec 09): every route acts on the signed-in member's own records.
const base = '/api/v1/users/me/subscription'

export const billingKeys = {
  all: ['billing'] as const,
  payments: ['billing', 'payments'] as const,
  // The last change billing answered that the member (GET /users/me) hasn't shown yet; client
  // state kept in the query cache so it outlives the page that made the change.
  pendingChange: ['billing', 'pendingChange'] as const,
}

export async function startCheckout(plan: PlanCode): Promise<CheckoutResponse> {
  const body: CheckoutRequest = { plan }
  const { content } = await apiRequest<CheckoutResponse>(`${base}/checkout`, {
    method: 'POST',
    body,
  })
  return content
}

// Re-reads the subscription from Mercado Pago; null when the member has none.
export async function syncSubscription(): Promise<SubscriptionResponse | null> {
  const { content } = await apiRequest<SubscriptionResponse | null>(`${base}/sync`, {
    method: 'POST',
  })
  return content ?? null
}

export async function pauseSubscription(months: number): Promise<SubscriptionResponse> {
  const body: PauseRequest = { months }
  const { content } = await apiRequest<SubscriptionResponse>(`${base}/pause`, {
    method: 'POST',
    body,
  })
  return content
}

export async function resumeSubscription(): Promise<SubscriptionResponse> {
  const { content } = await apiRequest<SubscriptionResponse>(`${base}/resume`, { method: 'POST' })
  return content
}

export async function cancelSubscription(): Promise<SubscriptionResponse> {
  const { content } = await apiRequest<SubscriptionResponse>(base, { method: 'DELETE' })
  return content
}

export interface PaymentsPage {
  payments: PaymentResponse[]
  offset: number
  limit: number
  total: number
}

// The payment history, newest first.
export async function listPayments(
  { offset, limit }: { offset: number; limit: number },
  signal?: AbortSignal,
): Promise<PaymentsPage> {
  const params = new URLSearchParams({
    offset: String(offset),
    limit: String(limit),
    sort: '-paidAt',
  })
  const { content, metadata } = await apiRequest<PaymentResponse[] | null>(
    `/api/v1/users/me/payments?${params}`,
    { signal },
  )
  const payments = content ?? []
  const pagination = metadata.pagination ?? { offset, limit, total: offset + payments.length }
  return { payments, ...pagination }
}
