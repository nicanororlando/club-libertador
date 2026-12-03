import type { ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router'

import type { RouteAccess } from '@/app/routeAccess'
import { PageError } from '@/components/layout/PageError'
import { PageLoading } from '@/components/layout/PageLoading'

import { resolveAccess } from './access'
import { SignInPrompt } from './SignInPrompt'
import { useViewer } from './useViewer'

interface RequireAccessProps {
  access: RouteAccess
  children: ReactNode
}

// Guards a page by its `access` level: visitors sign in, members without a membership go to the
// plans, and members with an unverified email go to /verificar-email.
export function RequireAccess({ access, children }: RequireAccessProps) {
  if (access === 'public' || access === 'device') return children
  return <GuardedPage access={access}>{children}</GuardedPage>
}

function GuardedPage({ access, children }: RequireAccessProps) {
  const viewer = useViewer()
  const location = useLocation()
  const from = `${location.pathname}${location.search}`
  const decision = resolveAccess(access, viewer)

  switch (decision.type) {
    case 'allow':
      return children
    case 'loading':
      return <PageLoading />
    case 'signIn':
      return <SignInPrompt returnTo={from} />
    case 'redirect':
      return <Navigate to={decision.to} replace state={{ from }} />
    case 'error':
      return <PageError />
  }
}
