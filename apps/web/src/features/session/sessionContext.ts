import { createContext, useContext } from 'react'

export type SessionStatus = 'loading' | 'anonymous' | 'authenticated'

export type SessionNotice = 'signInUnavailable' | 'signInFailed'

export interface SignInOptions {
  // Asks the identity provider for a fresh sign-in (for example to complete MFA).
  forceLogin?: boolean
  // An Auth0 connection to go straight to (for example 'google-oauth2' for a Google button).
  connection?: string
}

export interface Session {
  status: SessionStatus
  // False when the environment has no identity provider configured, or in pre-launch mode.
  signInAvailable: boolean
  // A failed sign-in callback.
  error: Error | undefined
  // Where the last sign-in asked to return (set by the sign-in callback).
  returnTo: string | undefined
  notice: SessionNotice | undefined
  dismissNotice: () => void
  signIn: (returnTo?: string, options?: SignInOptions) => Promise<void>
  signOut: (returnTo?: string) => Promise<void>
  // Gets a new access token (for example after the email was verified).
  refreshSession: () => Promise<void>
}

export const SessionContext = createContext<Session | undefined>(undefined)

export function useSession(): Session {
  const session = useContext(SessionContext)
  if (!session) throw new Error('useSession must be used inside SessionProvider')
  return session
}
