import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'

import { browserLocation } from '@/lib/browserLocation'
import { isSameOrigin } from '@/lib/sameOrigin'
import type { PlanCode, SubscriptionResponse } from '@/services/api-types'
import { ApiError } from '@/services/http'
import {
  billingKeys,
  cancelSubscription,
  listPayments,
  pauseSubscription,
  resumeSubscription,
  startCheckout,
} from '@/services/subscription'

import { recordBillingChange } from './useMembershipChange'

export const PAYMENTS_PAGE_SIZE = 10

// Where Mercado Pago's `init_point` lives (club-api passes it through as it comes): the Argentine
// and the global checkout, and the sandbox of test accounts.
const MERCADO_PAGO_CHECKOUT_ORIGINS = [
  'https://www.mercadopago.com.ar',
  'https://www.mercadopago.com',
  'https://sandbox.mercadopago.com.ar',
] as const

// Mercado Pago's checkout, or the local fake checkout on this same origin; always an absolute URL.
export function isAllowedCheckoutUrl(url: string): boolean {
  if (!URL.canParse(url)) return false
  return [window.location.origin, ...MERCADO_PAGO_CHECKOUT_ORIGINS].some((origin) =>
    isSameOrigin(url, origin),
  )
}

// Starts a subscription (or a plan change) and sends the member to pay.
export function useStartCheckout() {
  return useMutation({
    mutationFn: async (plan: PlanCode) => {
      const { checkoutUrl } = await startCheckout(plan)
      if (!isAllowedCheckoutUrl(checkoutUrl)) {
        throw new ApiError({ status: 201, code: 'invalid_response', errors: [] })
      }
      browserLocation.assign(checkoutUrl)
    },
  })
}

export function usePauseSubscription() {
  return useBillingChange(pauseSubscription)
}

export function useResumeSubscription() {
  return useBillingChange(resumeSubscription)
}

export function useCancelSubscription() {
  return useBillingChange(cancelSubscription)
}

// Every change billing answers refreshes the member, on every page (useMembershipChange).
function useBillingChange<Variables>(
  change: (variables: Variables) => Promise<SubscriptionResponse>,
) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: change,
    onSuccess: (subscription) => recordBillingChange(queryClient, subscription),
  })
}

export function usePayments() {
  return useInfiniteQuery({
    queryKey: billingKeys.payments,
    queryFn: ({ pageParam, signal }) =>
      listPayments({ offset: pageParam, limit: PAYMENTS_PAGE_SIZE }, signal),
    initialPageParam: 0,
    getNextPageParam: (last) =>
      last.offset + last.limit < last.total ? last.offset + last.limit : undefined,
  })
}
