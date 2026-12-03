import { BadgeCheck, MapPin, Phone, QrCode } from 'lucide-react'

import { HoursList } from '@/components/sections/business/HoursList'
import { Badge } from '@/components/ui/Badge'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { discoveryCopy, MAPS_SEARCH_URL, TOWN } from '@/data/es-AR/discovery'
import { redemptionLimitBadges } from '@/data/es-AR/promotion'
import { paths } from '@/data/paths'
import { canShowCredential } from '@/features/session/access'
import { useViewer } from '@/features/session/useViewer'
import { formatDate } from '@/lib/format'
import { promotionSrcSet } from '@/lib/imageSources'
import type { PromotionDetail } from '@/services/api-types'

const copy = discoveryCopy.detail

// The detail column is at most 48rem wide (max-w-3xl).
const DETAIL_SIZES = '(min-width: 48rem) 48rem, 100vw'

function mapsUrl(address: string): string {
  return `${MAPS_SEARCH_URL}${encodeURIComponent(`${address}, ${TOWN}`)}`
}

// tel: links keep only the digits and a leading +.
function telHref(phone: string): string {
  return `tel:${phone.replaceAll(/[^\d+]/g, '')}`
}

function DetailImage({ url }: { url: string | null }) {
  if (!url) return null
  const srcSet = promotionSrcSet(url)
  return (
    <img
      src={url}
      srcSet={srcSet}
      sizes={srcSet ? DETAIL_SIZES : undefined}
      alt=""
      width={1200}
      height={675}
      fetchPriority="high"
      className="aspect-video w-full rounded-card bg-surface-muted object-cover"
    />
  )
}

function BusinessContact({ promotion }: { promotion: PromotionDetail }) {
  return (
    <Card className="flex flex-col gap-6">
      <Heading level={4} as="h2">
        {promotion.businessName}
      </Heading>
      <dl className="grid gap-4 sm:grid-cols-2">
        <div>
          <dt className="text-ink-subtle">{copy.address}</dt>
          <dd>
            <a
              href={mapsUrl(promotion.businessAddress)}
              target="_blank"
              rel="noopener noreferrer"
              aria-label={copy.openMap(promotion.businessAddress)}
              className="inline-flex min-h-11 items-center gap-2 break-words text-primary underline"
            >
              <MapPin aria-hidden="true" className="size-5 shrink-0" />
              {promotion.businessAddress}
            </a>
          </dd>
        </div>
        <div>
          <dt className="text-ink-subtle">{copy.phone}</dt>
          <dd>
            <a
              href={telHref(promotion.businessPhone)}
              aria-label={copy.call(promotion.businessPhone)}
              className="inline-flex min-h-11 items-center gap-2 text-primary underline"
            >
              <Phone aria-hidden="true" className="size-5 shrink-0" />
              {promotion.businessPhone}
            </a>
          </dd>
        </div>
      </dl>
      <div className="flex flex-col gap-2">
        <Heading level={4} as="h3">
          {copy.hours}
        </Heading>
        <HoursList hours={promotion.businessHours} closedLabel={copy.closed} />
      </div>
    </Card>
  )
}

// The note on how to redeem, with the way to the live credential (spec 17) for members who have one.
function RedeemNote() {
  const viewer = useViewer()
  const withCredential = viewer.kind === 'member' && canShowCredential(viewer.me)
  return (
    <Card className="flex flex-wrap items-start gap-4 border-primary bg-primary-soft">
      <BadgeCheck aria-hidden="true" className="size-6 shrink-0 text-primary" />
      <div className="flex min-w-48 flex-1 flex-col gap-1">
        <Heading level={4} as="h2">
          {copy.redeemTitle}
        </Heading>
        <p className="text-ink">{copy.redeemNote}</p>
      </div>
      {withCredential && (
        <ButtonLink to={paths.credential} className="self-center">
          <QrCode aria-hidden="true" className="size-5" />
          {copy.showCredential}
        </ButtonLink>
      )}
    </Card>
  )
}

export function PromotionDetailView({ promotion }: { promotion: PromotionDetail }) {
  return (
    <article className="flex flex-col gap-8">
      <DetailImage url={promotion.imageUrl} />
      <div className="flex flex-col items-start gap-3">
        <div className="flex flex-wrap gap-2">
          <Badge tone="teal">{promotion.categoryName}</Badge>
          {promotion.redemptionLimit !== 'NONE' && (
            <Badge tone="lime">{redemptionLimitBadges[promotion.redemptionLimit]}</Badge>
          )}
        </div>
        <Heading level={2} as="h1" className="break-words">
          {promotion.title}
        </Heading>
        <p className="text-lead text-ink-muted">{promotion.businessName}</p>
        <p className="font-medium text-ink">{copy.expires(formatDate(promotion.expiresAt))}</p>
      </div>
      <p className="break-words whitespace-pre-line text-ink">{promotion.description}</p>
      <RedeemNote />
      <BusinessContact promotion={promotion} />
    </article>
  )
}
