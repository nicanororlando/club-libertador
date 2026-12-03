import { useCallback, useState, type FocusEvent, type RefObject } from 'react'

import { useDocumentVisible } from '@/hooks/useDocumentVisible'
import { usePrefersReducedMotion } from '@/hooks/usePrefersReducedMotion'

interface PlaybackOptions {
  count: number
  // Whether the tour is on screen: it starts advancing once the person scrolls to it.
  inView: boolean
  // The Pause/Play button: focusing it doesn't pause, so it can start the tour again.
  toggleRef: RefObject<HTMLButtonElement | null>
}

// Whether the tour advances on its own. It plays by default, but never by default with reduced
// motion (the person can still press Play); a Pause/Play choice or navigating by hand wins. It
// also waits while the page is hidden, the tour is off screen, the pointer rests on the slides
// or the focus is inside.
export function useTourPlayback({ count, inView, toggleRef }: PlaybackOptions) {
  const reducedMotion = usePrefersReducedMotion()
  const visible = useDocumentVisible()
  const [choice, setChoice] = useState<boolean | null>(null)
  const [hovering, setHovering] = useState(false)
  const [focused, setFocused] = useState(false)
  const playing = choice ?? !reducedMotion

  const toggle = useCallback(() => setChoice(!playing), [playing])
  const stop = useCallback(() => setChoice(false), [])

  const focusHandlers = {
    onFocus: (event: FocusEvent<HTMLElement>) => setFocused(event.target !== toggleRef.current),
    onBlur: (event: FocusEvent<HTMLElement>) => {
      if (!event.currentTarget.contains(event.relatedTarget)) setFocused(false)
    },
  }
  const hoverHandlers = {
    onPointerEnter: (event: { pointerType: string }) => {
      if (event.pointerType === 'mouse') setHovering(true)
    },
    onPointerLeave: () => setHovering(false),
  }

  return {
    playing,
    running: playing && visible && inView && !hovering && !focused && count > 1,
    toggle,
    stop,
    focusHandlers,
    hoverHandlers,
  }
}
