import { useCallback, useEffect, useRef, useState } from 'react'

// Who moved the carousel: the person (buttons, markers, swipes) or the auto-advance.
export type NavigationSource = 'user' | 'auto'

// Where `scrollend` is missing, a scroll that stops for this long has settled.
const SETTLE_FALLBACK_MS = 150

function centerOffset(track: HTMLElement, slide: Element): number {
  const trackBox = track.getBoundingClientRect()
  const slideBox = slide.getBoundingClientRect()
  return slideBox.left + slideBox.width / 2 - (trackBox.left + trackBox.width / 2)
}

function nearestSlide(track: HTMLElement): number {
  let nearest = 0
  let shortest = Number.POSITIVE_INFINITY
  Array.from(track.children).forEach((slide, index) => {
    const distance = Math.abs(centerOffset(track, slide))
    if (distance < shortest) {
      shortest = distance
      nearest = index
    }
  })
  return nearest
}

interface SnapCarouselOptions {
  // The slide the track settled on after scrolling, once per change.
  onSettle: (index: number, source: NavigationSource) => void
  // The person scrolled the track (a swipe, a trackpad or the arrow keys).
  onUserScroll: () => void
}

// A native scroll-snap track (one slide per view) driven by buttons: the current slide follows
// the scroll position, or the target of a pending scripted scroll so rapid clicks build on it.
export function useSnapCarousel({ onSettle, onUserScroll }: SnapCarouselOptions) {
  const trackRef = useRef<HTMLDivElement>(null)
  const [index, setIndex] = useState(0)
  const current = useRef(0)
  const pending = useRef<number | null>(null)
  const settled = useRef(0)
  const source = useRef<NavigationSource>('user')
  const callbacks = useRef({ onSettle, onUserScroll })

  useEffect(() => {
    callbacks.current = { onSettle, onUserScroll }
  })

  const show = useCallback((target: number) => {
    current.current = target
    setIndex(target)
  }, [])

  const goTo = useCallback(
    (target: number, by: NavigationSource) => {
      const track = trackRef.current
      const slide = track?.children[target]
      if (!track || !slide) return
      show(target)
      const offset = centerOffset(track, slide)
      if (Math.abs(offset) < 1) return
      pending.current = target
      source.current = by
      // scroll-behavior (smooth only without reduced motion) comes from the track's CSS.
      track.scrollBy({ left: offset })
    },
    [show],
  )

  // Where the track is going: rapid Previous/Next clicks build on the pending scroll.
  const target = useCallback(() => pending.current ?? current.current, [])

  // A touch, wheel or drag on the track hands control back to native scrolling.
  const release = useCallback(() => {
    pending.current = null
    source.current = 'user'
  }, [])

  useEffect(() => {
    const track = trackRef.current
    if (!track) return
    const supportsScrollEnd = 'onscrollend' in window
    let frame = 0
    let fallback = 0
    const settle = () => {
      const nearest = nearestSlide(track)
      // A scroll that settles short of the requested slide belongs to an earlier one.
      if (pending.current !== null && nearest !== pending.current) return
      pending.current = null
      show(nearest)
      if (nearest !== settled.current) {
        settled.current = nearest
        callbacks.current.onSettle(nearest, source.current)
      }
      source.current = 'user'
    }
    const onScroll = () => {
      if (!supportsScrollEnd) {
        window.clearTimeout(fallback)
        fallback = window.setTimeout(settle, SETTLE_FALLBACK_MS)
      }
      if (pending.current !== null) return
      callbacks.current.onUserScroll()
      if (frame) return
      frame = window.requestAnimationFrame(() => {
        frame = 0
        show(nearestSlide(track))
      })
    }
    track.addEventListener('scroll', onScroll, { passive: true })
    if (supportsScrollEnd) track.addEventListener('scrollend', settle)
    return () => {
      track.removeEventListener('scroll', onScroll)
      track.removeEventListener('scrollend', settle)
      window.cancelAnimationFrame(frame)
      window.clearTimeout(fallback)
    }
  }, [show])

  return { trackRef, index, goTo, target, release }
}
