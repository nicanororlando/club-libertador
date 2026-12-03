// Promotion images come from Cloudinary with a width transformation (club-api DeliveryUrl:
// `/image/upload/f_auto,q_auto,w_{width}/`): the same image at 600 px (cards) and 1200 px
// (detail) lets the browser pick by screen size. Local images (DEC-010) have one size.
const CLOUDINARY_WIDTH =
  /^(https:\/\/res\.cloudinary\.com\/[^/]+\/image\/upload\/f_auto,q_auto,)w_\d+(\/.+)$/

export const PROMOTION_IMAGE_WIDTHS = [600, 1200] as const

export function promotionSrcSet(url: string): string | undefined {
  const match = CLOUDINARY_WIDTH.exec(url)
  if (!match) return undefined
  const [, prefix, rest] = match
  return PROMOTION_IMAGE_WIDTHS.map((width) => `${prefix}w_${width}${rest} ${width}w`).join(', ')
}
