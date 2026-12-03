import { createContext, useContext } from 'react'

import type { DevSignInRequest, DevSignUpRequest } from '@/services/api-types'

// What the /ingresar page needs from the local identity provider (DEC-010). Only
// LocalSessionProvider provides it; with Auth0, sign-in stays on Universal Login.
export interface LocalSignIn {
  // Both reject with the API's error (for example invalid_credentials or email_taken).
  signIn: (credentials: DevSignInRequest) => Promise<void>
  signUp: (details: DevSignUpRequest) => Promise<void>
}

export const LocalSignInContext = createContext<LocalSignIn | undefined>(undefined)

export function useLocalSignIn(): LocalSignIn | undefined {
  return useContext(LocalSignInContext)
}
