import { useEffect, useRef } from 'react'

import { clock } from '@/lib/clock'

// Calls `onAdvance` after `intervalMs` on the same step while `running`. A pause keeps the time
// already spent on the step (the progress bar's CSS animation pauses the same way); a new step
// starts the full interval again.
export function useAutoAdvance(
  running: boolean,
  stepKey: number,
  intervalMs: number,
  onAdvance: () => void,
) {
  const advance = useRef(onAdvance)
  const progress = useRef({ step: stepKey, remaining: intervalMs })

  useEffect(() => {
    advance.current = onAdvance
  })

  useEffect(() => {
    if (!running) return
    if (progress.current.step !== stepKey)
      progress.current = { step: stepKey, remaining: intervalMs }
    const startedAt = clock.now()
    const timer = window.setTimeout(() => advance.current(), progress.current.remaining)
    return () => {
      window.clearTimeout(timer)
      const elapsed = clock.now() - startedAt
      progress.current.remaining = Math.max(0, progress.current.remaining - elapsed)
    }
  }, [running, stepKey, intervalMs])
}
