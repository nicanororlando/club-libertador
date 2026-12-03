import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'

import type { OwnPromotionResponse, PromotionRequest } from '@/services/api-types'
import { discoveryKeys } from '@/services/discovery'
import {
  createMyPromotion,
  deleteMyPromotion,
  getMyPromotion,
  promotionKeys,
  publishPromotionImage,
  updateMyPromotion,
} from '@/services/promotions'

export function useMyPromotion(enabled = true) {
  return useQuery({
    queryKey: promotionKeys.mine,
    queryFn: ({ signal }) => getMyPromotion(signal),
    enabled,
  })
}

export interface PromotionSubmission<Body = PromotionRequest> {
  body: Body
  // The cropped 16:9 photo to upload, when one was chosen.
  image: Blob | null
}

export interface SavedWithImage<Promotion> {
  promotion: Promotion
  // The content is saved even when the photo then fails; this says why it failed.
  imageError: unknown
}

export type PromotionSaved = SavedWithImage<OwnPromotionResponse>

interface SaveSteps<Promotion, Body> {
  save: (body: Body) => Promise<Promotion>
  publishImage: (
    promotion: Promotion,
    image: Blob,
    onProgress: (fraction: number) => void,
  ) => Promise<string>
  // Keeps each saved state (content, then the photo) in the query cache.
  store?: (promotion: Promotion) => void
  onSettled: () => Promise<unknown>
}

// Saves the content (create or edit), then uploads the photo with progress. A failed photo
// doesn't undo the saved content: it can be chosen again. Shared by the owner and the admins.
export function useSaveWithImage<Promotion extends { imageUrl: string | null }, Body>({
  save,
  publishImage,
  store,
  onSettled,
}: SaveSteps<Promotion, Body>) {
  const [progress, setProgress] = useState<number | null>(null)
  const mutation = useMutation({
    mutationFn: async ({
      body,
      image,
    }: PromotionSubmission<Body>): Promise<SavedWithImage<Promotion>> => {
      const promotion = await save(body)
      store?.(promotion)
      if (!image) return { promotion, imageError: null }
      setProgress(0)
      try {
        const imageUrl = await publishImage(promotion, image, setProgress)
        const withImage = { ...promotion, imageUrl }
        store?.(withImage)
        return { promotion: withImage, imageError: null }
      } catch (imageError) {
        return { promotion, imageError }
      } finally {
        setProgress(null)
      }
    },
    onSettled,
  })
  return { ...mutation, progress }
}

// The owner's promotion: the member feed shows it too.
export function useSavePromotion(mode: 'create' | 'edit') {
  const queryClient = useQueryClient()
  return useSaveWithImage({
    save: mode === 'create' ? createMyPromotion : updateMyPromotion,
    publishImage: (_promotion, image, onProgress) => publishPromotionImage(image, { onProgress }),
    store: (promotion: OwnPromotionResponse) =>
      queryClient.setQueryData(promotionKeys.mine, promotion),
    onSettled: () => queryClient.invalidateQueries({ queryKey: discoveryKeys.all }),
  })
}

export function useDeletePromotion() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: deleteMyPromotion,
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: promotionKeys.mine }),
        queryClient.invalidateQueries({ queryKey: discoveryKeys.all }),
      ])
    },
  })
}
