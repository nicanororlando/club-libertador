import { useEffect, useState, type RefObject } from 'react'

const supported = () => typeof IntersectionObserver === 'function'

// Whether the element has scrolled into view: its top is above the lower fifth of the viewport and
// it hasn't left at the top. Without IntersectionObserver (jsdom, very old browsers) it counts as
// in view, so nothing that depends on it stays off for good.
export function useInView(ref: RefObject<Element | null>): boolean {
  const [inView, setInView] = useState(() => !supported())

  useEffect(() => {
    const element = ref.current
    if (!element || !supported()) return
    const observer = new IntersectionObserver(
      ([entry]) => setInView(entry?.isIntersecting ?? false),
      { rootMargin: '0px 0px -20% 0px' },
    )
    observer.observe(element)
    return () => observer.disconnect()
  }, [ref])

  return inView
}
