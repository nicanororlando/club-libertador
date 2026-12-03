import { act, render, screen } from '@testing-library/react'
import { useRef } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { useInView } from './useInView'

type Callback = (entries: Partial<IntersectionObserverEntry>[]) => void

function stubIntersectionObserver() {
  const observers: { callback: Callback; disconnect: ReturnType<typeof vi.fn> }[] = []
  class FakeObserver {
    readonly disconnect = vi.fn<() => void>()
    constructor(callback: Callback) {
      observers.push({ callback, disconnect: this.disconnect })
    }
    observe() {}
  }
  vi.stubGlobal('IntersectionObserver', FakeObserver)
  return {
    report: (isIntersecting: boolean) =>
      act(() => observers.at(-1)?.callback([{ isIntersecting }])),
    observers,
  }
}

function Probe() {
  const ref = useRef<HTMLDivElement>(null)
  const inView = useInView(ref)
  return <div ref={ref}>{inView ? 'visible' : 'hidden'}</div>
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('useInView', () => {
  it('starts out of view and follows the observer', () => {
    const io = stubIntersectionObserver()
    render(<Probe />)
    expect(screen.getByText('hidden')).toBeInTheDocument()

    io.report(true)
    expect(screen.getByText('visible')).toBeInTheDocument()

    io.report(false)
    expect(screen.getByText('hidden')).toBeInTheDocument()
  })

  it('stops observing on unmount', () => {
    const io = stubIntersectionObserver()
    const { unmount } = render(<Probe />)

    unmount()

    expect(io.observers[0]?.disconnect).toHaveBeenCalled()
  })

  it('counts as in view where IntersectionObserver is missing', () => {
    vi.stubGlobal('IntersectionObserver', undefined)
    render(<Probe />)
    expect(screen.getByText('visible')).toBeInTheDocument()
  })
})
