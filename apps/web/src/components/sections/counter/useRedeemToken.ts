import { useEffect, useRef, useState } from 'react'

import { paths } from '@/data/paths'
import { redeem } from '@/services/redemptions'

import type { RedemptionOutcome } from './RedemptionResultScreen'

export type TokenRedemption = { kind: 'pending' } | RedemptionOutcome

// Verifies the scanned token exactly once per page (a ref survives React strict mode's second
// effect run), then takes the token out of the address bar so it isn't kept in the history or
// shared. A reload then opens the counter instead of resubmitting.
export function useRedeemToken(token: string): TokenRedemption {
  const [outcome, setOutcome] = useState<TokenRedemption>({ kind: 'pending' })
  const started = useRef(false)

  useEffect(() => {
    if (started.current) return
    started.current = true
    const verify = async () => {
      try {
        setOutcome({ kind: 'success', result: await redeem({ token }) })
      } catch (error) {
        setOutcome({ kind: 'failure', error })
      }
    }
    void verify()
    window.history.replaceState(window.history.state, '', paths.counter)
  }, [token])

  return outcome
}
