import {
  keepPreviousData,
  useInfiniteQuery,
  useMutation,
  useQueryClient,
} from '@tanstack/react-query'

import { useSaveWithImage } from '@/components/sections/promotion/usePromotion'
import {
  createAdminPromotion,
  deleteAdminPromotion,
  listAdminPromotions,
  publishAdminPromotionImage,
  updateAdminPromotion,
} from '@/services/adminCatalog'
import type {
  AdminPromotionCreateRequest,
  AdminPromotionResponse,
  PromotionRequest,
} from '@/services/api-types'
import { discoveryKeys } from '@/services/discovery'
import { promotionKeys } from '@/services/promotions'

import { adminKeys, type PromotionListFilters } from '../adminKeys'

export const PROMOTIONS_PAGE_SIZE = 20

export function useAdminPromotionList(filters: PromotionListFilters) {
  return useInfiniteQuery({
    queryKey: adminKeys.promotionList(filters),
    queryFn: ({ pageParam, signal }) =>
      listAdminPromotions({ ...filters, offset: pageParam, limit: PROMOTIONS_PAGE_SIZE }, signal),
    initialPageParam: 0,
    getNextPageParam: (last) =>
      last.offset + last.limit < last.total ? last.offset + last.limit : undefined,
    placeholderData: keepPreviousData,
  })
}

// A promotion change shows in the admin lists and stats, the member feed and the owner's page.
function useRefreshCatalog() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: adminKeys.all }),
      queryClient.invalidateQueries({ queryKey: discoveryKeys.all }),
      queryClient.invalidateQueries({ queryKey: promotionKeys.mine }),
    ])
}

function publishImage(
  promotion: AdminPromotionResponse,
  image: Blob,
  onProgress: (fraction: number) => void,
) {
  return publishAdminPromotionImage(promotion.id, image, { onProgress })
}

// Publishes a promotion on behalf of a business, then uploads its photo.
export function useCreateAdminPromotion() {
  const refresh = useRefreshCatalog()
  return useSaveWithImage({
    save: (body: AdminPromotionCreateRequest) => createAdminPromotion(body),
    publishImage,
    onSettled: refresh,
  })
}

export function useUpdateAdminPromotion(promotionId: string) {
  const refresh = useRefreshCatalog()
  return useSaveWithImage({
    save: (body: PromotionRequest) => updateAdminPromotion(promotionId, body),
    publishImage,
    onSettled: refresh,
  })
}

export function useDeleteAdminPromotion(promotionId: string) {
  const refresh = useRefreshCatalog()
  return useMutation({
    mutationFn: () => deleteAdminPromotion(promotionId),
    onSuccess: refresh,
  })
}
