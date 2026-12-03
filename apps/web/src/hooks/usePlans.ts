import { useQuery } from '@tanstack/react-query'

import { getPlans } from '@/services/plans'

const fiveMinutes = 5 * 60 * 1000

export const planKeys = {
  all: ['plans'] as const,
}

// Public pricing; the API caches it for five minutes too.
export function usePlans() {
  return useQuery({
    queryKey: planKeys.all,
    queryFn: ({ signal }) => getPlans(signal),
    staleTime: fiveMinutes,
  })
}
