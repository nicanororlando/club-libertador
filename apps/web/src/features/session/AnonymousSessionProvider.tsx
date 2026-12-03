import { useMemo, type ReactNode } from 'react'

import { SessionContext, type Session } from './sessionContext'
import { useSessionNotice } from './useSessionNotice'

// Used when the environment has no Auth0 tenant configured, and in pre-launch mode: everyone is
// a visitor, and "Ingresar" explains that sign-in isn't available instead of failing.
export function AnonymousSessionProvider({ children }: { children: ReactNode }) {
  const { notice, showNotice, dismissNotice } = useSessionNotice()

  const session = useMemo<Session>(
    () => ({
      status: 'anonymous',
      signInAvailable: false,
      error: undefined,
      returnTo: undefined,
      notice,
      dismissNotice,
      signIn: () => {
        showNotice('signInUnavailable')
        return Promise.resolve()
      },
      signOut: () => Promise.resolve(),
      refreshSession: () => Promise.resolve(),
    }),
    [notice, showNotice, dismissNotice],
  )

  return <SessionContext value={session}>{children}</SessionContext>
}
