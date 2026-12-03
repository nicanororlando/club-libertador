import { Suspense, type ReactNode } from 'react'
import { ErrorBoundary } from 'react-error-boundary'
import { useLocation } from 'react-router'

import { PageError } from '@/components/layout/PageError'
import { PageLoading } from '@/components/layout/PageLoading'
import { reportError } from '@/services/telemetry'

function handleError(error: unknown) {
  reportError(error, { boundary: 'route' })
}

// A failing page shows an error in place of its content; the shell around it keeps working.
export function RouteBoundary({ children }: { children: ReactNode }) {
  const { pathname } = useLocation()
  return (
    <ErrorBoundary fallback={<PageError />} onError={handleError} resetKeys={[pathname]}>
      <Suspense fallback={<PageLoading />}>{children}</Suspense>
    </ErrorBoundary>
  )
}
