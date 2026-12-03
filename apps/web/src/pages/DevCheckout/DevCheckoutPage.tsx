import { useMutation, useQuery } from '@tanstack/react-query'
import { useNavigate, useParams } from 'react-router'

import { PageLoading } from '@/components/layout/PageLoading'
import { Button } from '@/components/ui/Button'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { Section } from '@/components/ui/Section'
import { devCheckoutCopy as copy } from '@/data/es-AR/devCheckout'
import { paths } from '@/data/paths'
import { useViewer } from '@/features/session/useViewer'
import { formatDate, formatPrice } from '@/lib/format'
import type { DevCheckoutResult, DevPreapprovalResponse } from '@/services/api-types'
import {
  authorizeDevPreapproval,
  getDevPreapproval,
  rejectDevPreapproval,
} from '@/services/devCheckout'
import { ApiError } from '@/services/http'

function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.code === 'preapproval_not_found') return copy.errors.preapproval_not_found
    if (error.code === 'preapproval_not_pending') return copy.errors.preapproval_not_pending
  }
  return copy.errors.default
}

// Back to the app at the path Mercado Pago would return to (the API's public URL may be another
// local origin, for example the Vite dev server's).
function backPath({ backUrl }: DevCheckoutResult): string {
  const url = new URL(backUrl, window.location.origin)
  return `${url.pathname}${url.search}`
}

function Checkout({ preapproval }: { preapproval: DevPreapprovalResponse }) {
  const navigate = useNavigate()
  const viewer = useViewer()
  const holder = viewer.kind === 'member' ? viewer.me.displayName : ''
  const done = (result: DevCheckoutResult) => void navigate(backPath(result))
  const pay = useMutation({ mutationFn: authorizeDevPreapproval, onSuccess: done })
  const reject = useMutation({ mutationFn: rejectDevPreapproval, onSuccess: done })
  const busy = pay.isPending || reject.isPending
  const failed = pay.error ?? reject.error

  if (preapproval.status !== 'pending') {
    return (
      <Card className="flex flex-col items-start gap-4">
        <p className="text-ink">{copy.notPending}</p>
        <ButtonLink to={paths.membership}>{copy.toMembership}</ButtonLink>
      </Card>
    )
  }
  return (
    <Card className="flex flex-col gap-6">
      <dl className="grid gap-4 sm:grid-cols-2">
        <div>
          <dt className="text-ink-subtle">{copy.plan}</dt>
          <dd className="text-ink">{preapproval.planName}</dd>
        </div>
        <div>
          <dt className="text-ink-subtle">{copy.amount}</dt>
          <dd className="text-ink">{copy.perMonth(formatPrice(preapproval.amountArs))}</dd>
        </div>
        <div className="sm:col-span-2">
          <dt className="text-ink-subtle">{copy.card}</dt>
          <dd className="text-ink">{copy.cardValue(holder)}</dd>
        </div>
      </dl>
      {preapproval.trial && (
        <p className="text-ink-muted">{copy.trial(formatDate(preapproval.startDate))}</p>
      )}
      {failed && (
        <p role="alert" className="text-error">
          {errorMessage(failed)}
        </p>
      )}
      <div className="flex flex-wrap gap-3">
        <Button disabled={busy} onClick={() => pay.mutate(preapproval.id)}>
          {pay.isPending ? copy.paying : copy.pay}
        </Button>
        <Button variant="outline" disabled={busy} onClick={() => reject.mutate(preapproval.id)}>
          {reject.isPending ? copy.cancelling : copy.cancel}
        </Button>
      </div>
    </Card>
  )
}

function DevCheckout({ preapprovalId }: { preapprovalId: string }) {
  const preapproval = useQuery({
    queryKey: ['dev', 'preapprovals', preapprovalId],
    queryFn: ({ signal }) => getDevPreapproval(preapprovalId, signal),
  })
  if (preapproval.isPending) return <PageLoading label={copy.loading} />
  if (preapproval.isError) {
    return (
      <LoadError
        message={errorMessage(preapproval.error)}
        retryLabel={copy.retry}
        onRetry={() => void preapproval.refetch()}
      />
    )
  }
  return <Checkout preapproval={preapproval.data} />
}

// The local stand-in for Mercado Pago's checkout (DEC-010): routed only in the local environment.
export default function DevCheckoutPage() {
  const { id = '' } = useParams()
  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <div className="flex max-w-2xl flex-col gap-6">
          <div className="flex flex-col gap-3">
            <p className="font-mono text-eyebrow text-primary uppercase">{copy.eyebrow}</p>
            <Heading level={2} as="h1">
              {copy.title}
            </Heading>
            <p className="text-lead text-ink-muted">{copy.lead}</p>
          </div>
          <DevCheckout preapprovalId={id} />
        </div>
      </Section>
    </>
  )
}
