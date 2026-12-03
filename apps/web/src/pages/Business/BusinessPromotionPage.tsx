import { PageLoading } from '@/components/layout/PageLoading'
import { useMyBusiness } from '@/components/sections/business/useBusiness'
import { PromotionManager } from '@/components/sections/promotion/PromotionManager'
import { useMyPromotion } from '@/components/sections/promotion/usePromotion'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { Section } from '@/components/ui/Section'
import { promotionCopy as copy } from '@/data/es-AR/promotion'
import { paths } from '@/data/paths'

function PromotionArea() {
  const business = useMyBusiness()
  const promotion = useMyPromotion(Boolean(business.data))
  const failed = business.isError ? business : promotion.isError ? promotion : null

  if (failed) {
    return (
      <LoadError
        message={copy.loadError}
        retryLabel={copy.retry}
        onRetry={() => void failed.refetch()}
      />
    )
  }
  if (business.isPending) return <PageLoading label={copy.loading} />
  if (!business.data) {
    return (
      <Card className="flex flex-col items-start gap-4">
        <p className="text-ink">{copy.noBusiness}</p>
        <ButtonLink to={paths.businessRegister}>{copy.register}</ButtonLink>
      </Card>
    )
  }
  if (promotion.isPending) return <PageLoading label={copy.loading} />
  return <PromotionManager business={business.data} promotion={promotion.data ?? null} />
}

// /comercio/promocion (spec 14): the owner publishes, edits and deletes the business's promotion.
export default function BusinessPromotionPage() {
  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <div className="flex flex-col gap-6">
          <div className="flex flex-col items-start gap-3">
            <Heading level={2} as="h1">
              {copy.title}
            </Heading>
            <ButtonLink to={paths.business} variant="ghost" className="-ml-6">
              {copy.back}
            </ButtonLink>
          </div>
          <PromotionArea />
        </div>
      </Section>
    </>
  )
}
