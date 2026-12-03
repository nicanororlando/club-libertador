import { useCallback, useState } from 'react'

const keyFor = (memberId: string) => `club-libertador:welcome-card-dismissed:${memberId}`

function readDismissed(memberId: string): boolean {
  try {
    return localStorage.getItem(keyFor(memberId)) !== null
  } catch {
    // Storage blocked (private mode, policies): the card shows again next time.
    return false
  }
}

// Whether this member already closed the "¡Ya sos socio!" card on this device; closing it is
// remembered per member, so another account on the same phone still sees its own card.
export function useWelcomeCardDismissal(memberId: string) {
  const [dismissed, setDismissed] = useState(() => readDismissed(memberId))
  const dismiss = useCallback(() => {
    setDismissed(true)
    try {
      localStorage.setItem(keyFor(memberId), '1')
    } catch {
      // Not remembered: closing still hides it for this visit.
    }
  }, [memberId])
  return { dismissed, dismiss }
}
