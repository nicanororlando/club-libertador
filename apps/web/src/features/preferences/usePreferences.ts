import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { useSession } from '@/features/session/sessionContext'
import { sessionKeys } from '@/features/session/useMe'
import type { PreferencesResponse } from '@/services/api-types'
import { getPreferences, preferencesKeys, updatePreferences } from '@/services/preferences'
import { getMe } from '@/services/users'

const fiveMinutes = 5 * 60 * 1000
const saveKey = ['members', 'preferences', 'save'] as const

// The member as already loaded by the page or the header. A passive observer: it never fetches
// `me` itself, so mounting it everywhere (PreferencesSync) adds no request and never retries one
// (for example after a rejected token cleared the cache).
function useLoadedMe() {
  const { status } = useSession()
  const me = useQuery({
    queryKey: sessionKeys.me,
    queryFn: ({ signal }) => getMe(signal),
    enabled: false,
  })
  return status === 'authenticated' ? me.data : undefined
}

// The member's preferences; only members with a verified email have them (policy `Member`).
export function usePreferences() {
  const me = useLoadedMe()
  return useQuery({
    queryKey: preferencesKeys.mine,
    queryFn: ({ signal }) => getPreferences(signal),
    staleTime: fiveMinutes,
    enabled: me?.emailVerified === true,
  })
}

// Saves the whole set (PUT). The change shows at once (optimistic) and saves run one at a time, in
// order; once the last one settles, the cache takes the API's answer (or reloads after a failure).
export function useSavePreferences() {
  const queryClient = useQueryClient()
  const isLastSave = () => queryClient.isMutating({ mutationKey: saveKey }) <= 1
  return useMutation({
    mutationKey: saveKey,
    scope: { id: saveKey.join('.') },
    mutationFn: updatePreferences,
    onMutate: async (next: PreferencesResponse) => {
      await queryClient.cancelQueries({ queryKey: preferencesKeys.mine })
      queryClient.setQueryData(preferencesKeys.mine, next)
    },
    onSuccess: (saved) => {
      if (isLastSave()) queryClient.setQueryData(preferencesKeys.mine, saved)
    },
    onError: async () => {
      if (isLastSave()) await queryClient.invalidateQueries({ queryKey: preferencesKeys.mine })
    },
  })
}
