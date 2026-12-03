import {
  keepPreviousData,
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query'

import {
  activateBusiness,
  getAdminBusiness,
  listAdminBusinesses,
  suspendBusiness,
  updateAdminBusiness,
} from '@/services/adminCatalog'
import type { AdminBusinessResponse, BusinessRequest, BusinessStatus } from '@/services/api-types'
import { discoveryKeys } from '@/services/discovery'

import { adminKeys, type BusinessListFilters } from '../adminKeys'

export const BUSINESSES_PAGE_SIZE = 20
export const BUSINESS_SEARCH_SIZE = 20

export function useAdminBusinessList(filters: BusinessListFilters) {
  return useInfiniteQuery({
    queryKey: adminKeys.businessList(filters),
    queryFn: ({ pageParam, signal }) =>
      listAdminBusinesses(
        {
          q: filters.q || undefined,
          status: filters.status,
          sort: filters.sort,
          offset: pageParam,
          limit: BUSINESSES_PAGE_SIZE,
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

export function useAdminBusiness(businessId: string | undefined) {
  return useQuery({
    queryKey: adminKeys.business(businessId ?? ''),
    queryFn: ({ signal }) => getAdminBusiness(businessId ?? '', signal),
    enabled: businessId !== undefined,
  })
}

// The first businesses whose name starts with `q`, by name (the business pickers).
export function useBusinessSearch(q: string, status?: BusinessStatus) {
  return useQuery({
    queryKey: adminKeys.businessSearch(q, status),
    queryFn: ({ signal }) =>
      listAdminBusinesses(
        { q: q || undefined, status, sort: 'name', offset: 0, limit: BUSINESS_SEARCH_SIZE },
        signal,
      ),
    placeholderData: keepPreviousData,
  })
}

// A moderated business changes the admin lists and stats and what members see in the feed.
function useStoreBusiness(businessId: string) {
  const queryClient = useQueryClient()
  return async (business: AdminBusinessResponse) => {
    queryClient.setQueryData(adminKeys.business(businessId), business)
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: adminKeys.all }),
      queryClient.invalidateQueries({ queryKey: discoveryKeys.all }),
    ])
  }
}

export function useUpdateAdminBusiness(businessId: string) {
  const store = useStoreBusiness(businessId)
  return useMutation({
    mutationFn: (body: BusinessRequest) => updateAdminBusiness(businessId, body),
    onSuccess: store,
  })
}

export function useSuspendBusiness(businessId: string) {
  const store = useStoreBusiness(businessId)
  return useMutation({
    mutationFn: (reason: string) => suspendBusiness(businessId, reason),
    onSuccess: store,
  })
}

export function useActivateBusiness(businessId: string) {
  const store = useStoreBusiness(businessId)
  return useMutation({
    mutationFn: () => activateBusiness(businessId),
    onSuccess: store,
  })
}
