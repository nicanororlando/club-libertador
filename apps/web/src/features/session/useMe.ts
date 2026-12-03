import { useQuery } from '@tanstack/react-query'

import { getMe } from '@/services/users'

import { useSession } from './sessionContext'

export const sessionKeys = {
  me: ['session', 'me'] as const,
}

const fiveMinutes = 5 * 60 * 1000

// The signed-in member as the API sees them (plan, entitlement, verified email, admin role).
export function useMe() {
  const { status } = useSession()
  return useQuery({
    queryKey: sessionKeys.me,
    queryFn: ({ signal }) => getMe(signal),
    staleTime: fiveMinutes,
    enabled: status === 'authenticated',
  })
}
