import { useEffect, useState } from 'react'

import { clock } from '@/lib/clock'

// "Now" (clock.now()), re-read every `intervalMs`: a live clock and countdowns.
export function useNow(intervalMs = 1000): number {
  const [now, setNow] = useState(() => clock.now())

  useEffect(() => {
    const timer = window.setInterval(() => setNow(clock.now()), intervalMs)
    return () => window.clearInterval(timer)
  }, [intervalMs])

  return now
}
