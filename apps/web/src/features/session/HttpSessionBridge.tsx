import { useEffect, useRef } from 'react'

import { onUnauthorized, setAccessTokenProvider, type UnauthorizedReason } from '@/services/http'

interface HttpSessionBridgeProps {
  getAccessToken: () => Promise<string>
  // What the session does when the API rejects the token (or asks for MFA): renew it or sign in.
  onRejected: (reason: UnauthorizedReason) => Promise<void>
}

// Gives http.ts the access tokens for bearer calls and lets the session react when the API
// rejects them. Render it before the children, so its effects run before any page asks for data.
export function HttpSessionBridge({ getAccessToken, onRejected }: HttpSessionBridgeProps) {
  const handling = useRef(false)

  useEffect(() => setAccessTokenProvider(() => getAccessToken()), [getAccessToken])

  useEffect(() => {
    const handle = async (reason: UnauthorizedReason) => {
      if (handling.current) return
      handling.current = true
      try {
        await onRejected(reason)
      } finally {
        handling.current = false
      }
    }
    return onUnauthorized((reason) => void handle(reason))
  }, [onRejected])

  return null
}
