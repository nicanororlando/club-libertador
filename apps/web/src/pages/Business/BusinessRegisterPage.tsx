import { useNavigate } from 'react-router'

import { PageLoading } from '@/components/layout/PageLoading'
import { BusinessForm } from '@/components/sections/business/BusinessForm'
import { emptyBusinessForm } from '@/components/sections/business/businessFormValues'
import { useMyBusiness, useRegisterBusiness } from '@/components/sections/business/useBusiness'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { Section } from '@/components/ui/Section'
import { businessCopy } from '@/data/es-AR/business'
import { paths } from '@/data/paths'

const copy = businessCopy.registerPage

function Registration() {
  const navigate = useNavigate()
  const existing = useMyBusiness()
  const register = useRegisterBusiness()

  if (existing.isPending) return <PageLoading label={businessCopy.loading} />
  if (existing.isError) {
    return (
      <LoadError
        message={businessCopy.loadError}
        retryLabel={businessCopy.retry}
        onRetry={() => void existing.refetch()}
      />
    )
  }
  // One business per owner.
  if (existing.data) {
    return (
      <Card className="flex flex-col items-start gap-4">
        <p className="text-ink">{copy.alreadyRegistered}</p>
        <ButtonLink to={paths.business}>{copy.toBusiness}</ButtonLink>
      </Card>
    )
  }
  return (
    <BusinessForm
      initial={emptyBusinessForm()}
      submitLabel={copy.submit}
      pendingLabel={copy.pending}
      pending={register.isPending}
      error={register.error}
      onSubmit={(body) =>
        register.mutate(body, {
          onSuccess: () => void navigate(paths.business, { state: { notice: copy.done } }),
        })
      }
    />
  )
}

export default function BusinessRegisterPage() {
  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <div className="flex max-w-3xl flex-col gap-6">
          <div className="flex flex-col gap-3">
            <Heading level={2} as="h1">
              {copy.title}
            </Heading>
            <p className="text-lead text-ink-muted">{copy.lead}</p>
          </div>
          <Registration />
        </div>
      </Section>
    </>
  )
}
