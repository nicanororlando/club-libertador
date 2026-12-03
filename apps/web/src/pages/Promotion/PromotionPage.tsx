import { ArrowLeft } from 'lucide-react'
import { useParams } from 'react-router'

import { PageLoading } from '@/components/layout/PageLoading'
import { PromotionDetailView } from '@/components/sections/discovery/PromotionDetailView'
import { isSubscriptionRequired } from '@/components/sections/discovery/discoveryErrors'
import { SubscriptionRequired } from '@/components/sections/discovery/SubscriptionRequired'
import { usePromotionDetail } from '@/components/sections/discovery/useDiscovery'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { Section } from '@/components/ui/Section'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { paths } from '@/data/paths'
import { ApiError } from '@/services/http'

const copy = discoveryCopy.detail

function isNotFound(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404
}

function NotAvailable() {
  return (
    <div className="flex flex-col items-start gap-4">
      <Heading level={2} as="h1">
        {copy.notFound}
      </Heading>
      <p className="text-lead text-ink-muted">{copy.notFoundDescription}</p>
    </div>
  )
}

type Detail = ReturnType<typeof usePromotionDetail>

function PromotionBody({ promotion }: { promotion: Detail }) {
  if (promotion.isPending) return <PageLoading label={copy.loading} />
  if (promotion.isError) {
    if (isNotFound(promotion.error)) return <NotAvailable />
    if (isSubscriptionRequired(promotion.error)) return <SubscriptionRequired headingLevel="h1" />
    return (
      <LoadError
        message={copy.loadError}
        retryLabel={copy.retry}
        onRetry={() => void promotion.refetch()}
      />
    )
  }
  return <PromotionDetailView promotion={promotion.data} />
}

function PromotionContent({ promotionId }: { promotionId: string }) {
  const promotion = usePromotionDetail(promotionId)
  const title = promotion.data
    ? copy.documentTitle(promotion.data.title)
    : copy.defaultDocumentTitle
  return (
    <>
      <title>{title}</title>
      <PromotionBody promotion={promotion} />
    </>
  )
}

// /promociones/:promotionId (spec 15): shareable; only members with access see it.
export default function PromotionPage() {
  const { promotionId = '' } = useParams()
  return (
    <Section className="pt-10 lg:pt-14">
      <div className="mx-auto flex max-w-3xl flex-col gap-6">
        <ButtonLink to={paths.home} variant="ghost" className="-ml-6 self-start">
          <ArrowLeft aria-hidden="true" className="size-5" />
          {copy.back}
        </ButtonLink>
        <PromotionContent key={promotionId} promotionId={promotionId} />
      </div>
    </Section>
  )
}
