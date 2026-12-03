import { QueryClient } from '@tanstack/react-query'

import { ApiError } from '@/services/http'

// One retry for network and server failures; a 4xx won't change by asking again.
export function shouldRetry(failureCount: number, error: unknown): boolean {
  if (error instanceof ApiError && error.status >= 400 && error.status < 500) return false
  return failureCount < 1
}

export function createQueryClient({ retryDelay }: { retryDelay?: number } = {}): QueryClient {
  return new QueryClient({
    defaultOptions: {
      // retryDelay is only overridden by tests (0), so error states don't wait for the real backoff.
      queries: {
        retry: shouldRetry,
        refetchOnWindowFocus: false,
        ...(retryDelay === undefined ? {} : { retryDelay }),
      },
    },
  })
}
