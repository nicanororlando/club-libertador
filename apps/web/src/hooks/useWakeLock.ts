import { useEffect } from 'react'

// Keeps the screen on while the page is visible (Screen Wake Lock API). The browser releases the
// lock when the page is hidden, so it is requested again each time the page shows; it is released
// on unmount. Where the API is missing or refuses (battery saver), the screen just follows the
// system timeout: the page works the same.
export function useWakeLock(): void {
  useEffect(() => {
    const wakeLock = navigator.wakeLock
    if (!wakeLock) return
    let sentinel: WakeLockSentinel | undefined
    let active = true

    const acquire = async () => {
      if (document.visibilityState !== 'visible' || (sentinel && !sentinel.released)) return
      try {
        const next = await wakeLock.request('screen')
        if (active) sentinel = next
        else await next.release()
      } catch {
        // Refused (NotAllowedError): optional, nothing to tell the member.
      }
    }
    const onVisibility = () => void acquire()

    void acquire()
    document.addEventListener('visibilitychange', onVisibility)
    return () => {
      active = false
      document.removeEventListener('visibilitychange', onVisibility)
      void sentinel?.release()
    }
  }, [])
}
