import { QueryErrorResetBoundary } from '@tanstack/react-query'
import { Suspense, type ReactNode } from 'react'
import { ErrorBoundary, type FallbackProps } from 'react-error-boundary'

import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { adminCopy } from '@/data/es-AR/admin'
import { reportError } from '@/services/telemetry'

const copy = adminCopy.dashboard

function handleError(error: unknown) {
  reportError(error, { boundary: 'dashboard-card' })
}

function CardError({ resetErrorBoundary }: FallbackProps) {
  return <LoadError message={copy.cardError} retryLabel={copy.retry} onRetry={resetErrorBoundary} />
}

// A dashboard card loads and fails on its own (Suspense + ErrorBoundary), so one failing source
// never hides the others. Later specs add their cards next to this one.
export function DashboardCard({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Card as="article" className="flex flex-col gap-4">
      <Heading level={4} as="h2">
        {title}
      </Heading>
      <QueryErrorResetBoundary>
        {({ reset }) => (
          <ErrorBoundary onReset={reset} onError={handleError} FallbackComponent={CardError}>
            <Suspense fallback={<output className="text-ink-subtle">{copy.loading}</output>}>
              {children}
            </Suspense>
          </ErrorBoundary>
        )}
      </QueryErrorResetBoundary>
    </Card>
  )
}
