import { ImageOff } from 'lucide-react'
import { Link } from 'react-router'

import { Badge } from '@/components/ui/Badge'
import { Card } from '@/components/ui/Card'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { formatDate } from '@/lib/format'
import { promotionSrcSet } from '@/lib/imageSources'
import type { PromotionSummary } from '@/services/api-types'

const copy = discoveryCopy.card

// 1 column on phones, 2 from `sm`, 3 from `lg` (the site container is at most 1200 px).
const CARD_SIZES = '(min-width: 64rem) 23rem, (min-width: 40rem) 50vw, 100vw'

// How the browser loads the card image: the first cards of the feed are above the fold (the
// first one is the likely LCP), the rest load as they scroll near.
export type CardImageLoading = 'priority' | 'eager' | 'lazy'

export type PromotionCardContent = Pick<
  PromotionSummary,
  'title' | 'businessName' | 'categoryName' | 'imageUrl' | 'expiresAt'
>

interface PromotionCardProps {
  promotion: PromotionCardContent
  // The detail page; a preview card isn't a link.
  to?: string
  imageLoading?: CardImageLoading
  headingLevel?: 'h2' | 'h3'
}

function CardImage({ url, loading }: { url: string | null; loading: CardImageLoading }) {
  if (!url) {
    return (
      <div className="flex aspect-video w-full flex-col items-center justify-center gap-2 bg-surface-muted text-ink-subtle">
        <ImageOff aria-hidden="true" />
        <span>{copy.noImage}</span>
      </div>
    )
  }
  const srcSet = promotionSrcSet(url)
  return (
    <img
      src={url}
      srcSet={srcSet}
      sizes={srcSet ? CARD_SIZES : undefined}
      alt=""
      width={600}
      height={338}
      loading={loading === 'lazy' ? 'lazy' : undefined}
      fetchPriority={loading === 'priority' ? 'high' : undefined}
      decoding="async"
      className="aspect-video w-full bg-surface-muted object-cover"
    />
  )
}

// An image-first promotion card: the photo, the category, the title (the link to the detail),
// the business and the expiry. The whole card is the link's click area.
export function PromotionCard({
  promotion,
  to,
  imageLoading = 'lazy',
  headingLevel: HeadingTag = 'h3',
}: PromotionCardProps) {
  return (
    <Card
      as="article"
      interactive={Boolean(to)}
      className="relative flex h-full flex-col overflow-hidden p-0"
    >
      <CardImage url={promotion.imageUrl} loading={imageLoading} />
      <div className="flex flex-1 flex-col items-start gap-2 p-6">
        <Badge tone="teal">{promotion.categoryName}</Badge>
        <HeadingTag className="text-card-title break-words text-ink">
          {to ? (
            <Link
              to={to}
              className="after:absolute after:inset-0 after:rounded-card focus-visible:outline-none focus-visible:after:outline-2 focus-visible:after:outline-primary"
            >
              {promotion.title}
            </Link>
          ) : (
            promotion.title
          )}
        </HeadingTag>
        <p className="text-ink-muted">{promotion.businessName}</p>
        <p className="mt-auto text-ink-subtle">{copy.expires(formatDate(promotion.expiresAt))}</p>
      </div>
    </Card>
  )
}
