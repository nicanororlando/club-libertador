import type {
  OwnPromotionResponse,
  PromotionImageResponse,
  PromotionRequest,
  UploadTicket,
} from './api-types'
import { ApiError, apiRequest, uploadForm } from './http'

// The owner's promotion (spec 14): only through the business's `me` routes.
const mine = '/api/v1/businesses/me/promotion'

// The image storage a ticket may send the file to: Cloudinary's upload API, or this origin (the
// local storage of DEC-010, /api/dev/media/upload).
const CLOUDINARY_UPLOAD = /^https:\/\/api\.cloudinary\.com\/v1_1\/[\w-]+\/image\/upload$/

export const promotionKeys = {
  mine: ['catalog', 'promotions', 'me'] as const,
}

// The active promotion, or the most recent ended one; null when the business never had one.
export async function getMyPromotion(signal?: AbortSignal): Promise<OwnPromotionResponse | null> {
  try {
    const { content } = await apiRequest<OwnPromotionResponse>(mine, { signal })
    return content
  } catch (error) {
    if (error instanceof ApiError && error.code === 'promotion_not_found') return null
    throw error
  }
}

export async function createMyPromotion(body: PromotionRequest): Promise<OwnPromotionResponse> {
  const { content } = await apiRequest<OwnPromotionResponse>(mine, { method: 'POST', body })
  return content
}

export async function updateMyPromotion(body: PromotionRequest): Promise<OwnPromotionResponse> {
  const { content } = await apiRequest<OwnPromotionResponse>(mine, { method: 'PUT', body })
  return content
}

export async function deleteMyPromotion(): Promise<void> {
  await apiRequest(mine, { method: 'DELETE' })
}

export async function requestImageUpload(base: string = mine): Promise<UploadTicket> {
  const { content } = await apiRequest<UploadTicket>(`${base}/image-uploads`, { method: 'POST' })
  return content
}

function isLocalUpload(url: string): boolean {
  return url.startsWith('/api/')
}

// Sends the file with the ticket's signed fields, like a form post to Cloudinary; answers the
// storage id to confirm (the ticket's `public_id`).
export async function uploadImage(
  ticket: UploadTicket,
  image: Blob,
  options: { signal?: AbortSignal; onProgress?: (fraction: number) => void } = {},
): Promise<string> {
  const local = isLocalUpload(ticket.uploadUrl)
  const storageId = ticket.fields.public_id
  if ((!local && !CLOUDINARY_UPLOAD.test(ticket.uploadUrl)) || !storageId) {
    throw new ApiError({ status: 0, code: 'invalid_upload_ticket', errors: [] })
  }
  const form = new FormData()
  for (const [name, value] of Object.entries(ticket.fields)) form.append(name, value)
  form.append('file', image, 'promocion.jpg')
  try {
    await uploadForm(ticket.uploadUrl, form, { ...options, auth: local ? 'bearer' : 'none' })
  } catch (error) {
    // Cloudinary answers a rejected file with its own 400 body, not our envelope.
    if (error instanceof ApiError && error.status === 400 && error.code === 'unknown_error') {
      throw new ApiError({ status: 400, code: 'invalid_image', errors: [] })
    }
    throw error
  }
  return storageId
}

export async function confirmImage(storageId: string, base: string = mine): Promise<string> {
  const { content } = await apiRequest<PromotionImageResponse>(`${base}/image`, {
    method: 'PUT',
    body: { storageId },
  })
  return content.imageUrl
}

export interface ImageUploadOptions {
  signal?: AbortSignal
  onProgress?: (fraction: number) => void
  // The promotion's route: the owner's (default) or an admin's /admin/promotions/{id}.
  base?: string
}

// The whole image flow: a ticket, the direct upload with progress, then the server-side check.
export async function publishPromotionImage(
  image: Blob,
  { base = mine, ...options }: ImageUploadOptions = {},
): Promise<string> {
  const ticket = await requestImageUpload(base)
  const storageId = await uploadImage(ticket, image, options)
  return confirmImage(storageId, base)
}
