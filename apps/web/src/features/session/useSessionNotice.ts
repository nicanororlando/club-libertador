import { useCallback, useState } from 'react'

import type { SessionNotice } from './sessionContext'

export function useSessionNotice() {
  const [notice, setNotice] = useState<SessionNotice>()
  const dismissNotice = useCallback(() => setNotice(undefined), [])
  return { notice, showNotice: setNotice, dismissNotice }
}
