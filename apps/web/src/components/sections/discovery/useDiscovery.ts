import { keepPreviousData, useInfiniteQuery, useQuery } from '@tanstack/react-query'

import {
  discoveryKeys,
  getPromotion,
  listPromotions,
  type PromotionFeedFilters,
} from '@/services/discovery'

export const FEED_PAGE_SIZE = 20

export function usePromotionFeed(filters: PromotionFeedFilters) {
  return useInfiniteQuery({
    queryKey: discoveryKeys.feed(filters),
    queryFn: ({ pageParam, signal }) =>
      listPromotions({ ...filters, offset: pageParam, limit: FEED_PAGE_SIZE }, signal),
    initialPageParam: 0,
    getNextPageParam: (last) =>
      last.offset + last.limit < last.total ? last.offset + last.limit : undefined,
    // Keeps the current cards on screen while another search or category loads.
    placeholderData: keepPreviousData,
  })
}

export function usePromotionDetail(promotionId: string) {
  return useQuery({
    queryKey: discoveryKeys.detail(promotionId),
    queryFn: ({ signal }) => getPromotion(promotionId, signal),
  })
}
