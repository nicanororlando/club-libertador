import { PageLoading } from '@/components/layout/PageLoading'
import { BusinessForm } from '@/components/sections/business/BusinessForm'
import { businessFormFrom } from '@/components/sections/business/businessFormValues'
import { useMyBusiness, useUpdateBusiness } from '@/components/sections/business/useBusiness'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { Section } from '@/components/ui/Section'
import { businessCopy } from '@/data/es-AR/business'
import { paths } from '@/data/paths'
import { cn } from '@/lib/cn'

const copy = businessCopy.profilePage

function ProfileEditor() {
  const business = useMyBusiness()
  const update = useUpdateBusiness()

  if (business.isPending) return <PageLoading label={businessCopy.loading} />
  if (business.isError) {
    return (
      <LoadError
        message={businessCopy.loadError}
        retryLabel={businessCopy.retry}
        onRetry={() => void business.refetch()}
      />
    )
  }
  if (!business.data) {
    return (
      <Card className="flex flex-col items-start gap-4">
        <p className="text-ink">{copy.notFound}</p>
        <ButtonLink to={paths.businessRegister}>{copy.register}</ButtonLink>
      </Card>
    )
  }
  const suspended = business.data.status === 'SUSPENDED'
  const done = update.isSuccess ? copy.done : ''
  return (
    <>
      {suspended && <p className="text-ink-muted">{businessCopy.summary.suspended}</p>}
      {/* Stays mounted (as sr-only while empty) so the message is announced. */}
      <output className={cn('block text-lead text-primary', !done && 'sr-only')}>{done}</output>
      <BusinessForm
        key={business.data.id}
        initial={businessFormFrom(business.data)}
        submitLabel={copy.submit}
        pendingLabel={copy.pending}
        pending={update.isPending}
        error={update.error}
        disabled={suspended}
        onSubmit={(body) => update.mutate(body)}
      />
    </>
  )
}

export default function BusinessProfilePage() {
  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <div className="flex max-w-3xl flex-col gap-6">
          <div className="flex flex-col items-start gap-3">
            <Heading level={2} as="h1">
              {copy.title}
            </Heading>
            <ButtonLink to={paths.business} variant="ghost" className="-ml-6">
              {copy.back}
            </ButtonLink>
          </div>
          <ProfileEditor />
        </div>
      </Section>
    </>
  )
}
