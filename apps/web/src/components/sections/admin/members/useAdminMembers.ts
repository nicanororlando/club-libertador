import {
  keepPreviousData,
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query'

import {
  getAdminMember,
  endComplimentaryAccess,
  grantComplimentaryAccess,
  listAdminMembers,
  setAdminRole,
} from '@/services/adminMembers'
import type { ComplimentaryRequest } from '@/services/api-types'

import { adminKeys, type MemberListFilters } from '../adminKeys'

export const MEMBERS_PAGE_SIZE = 20

export function useAdminMemberList(filters: MemberListFilters) {
  return useInfiniteQuery({
    queryKey: adminKeys.memberList(filters),
    queryFn: ({ pageParam, signal }) =>
      listAdminMembers(
        {
          q: filters.q || undefined,
          status: filters.status,
          sort: filters.sort,
          offset: pageParam,
          limit: MEMBERS_PAGE_SIZE,
        },
        signal,
      ),
    initialPageParam: 0,
    getNextPageParam: (last) =>
      last.offset + last.limit < last.total ? last.offset + last.limit : undefined,
    // Keeps the current rows on screen while a new search loads.
    placeholderData: keepPreviousData,
  })
}

export function useAdminMember(memberId: string | undefined) {
  return useQuery({
    queryKey: adminKeys.member(memberId ?? ''),
    queryFn: ({ signal }) => getAdminMember(memberId ?? '', signal),
    enabled: memberId !== undefined,
  })
}

// Changes to a member refresh the whole admin area (list, detail and stats).
function useRefreshAdmin() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: adminKeys.all })
}

export function useGrantComplimentary(memberId: string) {
  const queryClient = useQueryClient()
  const refresh = useRefreshAdmin()
  return useMutation({
    mutationFn: (body: ComplimentaryRequest) => grantComplimentaryAccess(memberId, body),
    onSuccess: async (detail) => {
      queryClient.setQueryData(adminKeys.member(memberId), detail)
      await refresh()
    },
  })
}

export function useEndComplimentary(memberId: string) {
  const refresh = useRefreshAdmin()
  return useMutation({
    mutationFn: () => endComplimentaryAccess(memberId),
    onSuccess: refresh,
  })
}

export function useSetAdminRole(memberId: string) {
  const refresh = useRefreshAdmin()
  return useMutation({
    mutationFn: (isAdmin: boolean) => setAdminRole(memberId, isAdmin),
    onSuccess: refresh,
  })
}
