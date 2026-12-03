import { act, fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { welcomeCopy } from '@/data/es-AR/welcome'

import { ADVANCE_INTERVAL_MS, WelcomeTour, type TourStep } from './WelcomeTour'

const copy = welcomeCopy.tour

const steps: TourStep[] = ['Elegí', 'Descubrí', 'Mostrá', 'Listo'].map((title, index) => ({
  id: `paso-${index}`,
  title,
  description: `Descripción ${index + 1}`,
  illustration: (live) => <p>{live ? 'en vivo' : 'quieto'}</p>,
}))

function renderTour() {
  return render(<WelcomeTour steps={steps} />)
}

// One timer at a time: the next step's timer starts once React commits the step.
const advance = (ms: number) => act(() => vi.advanceTimersByTime(ms))

// A step's marker ("Paso 2 Descubrí"); the current one has aria-current="step".
function marker(position: number) {
  return screen.getByRole('button', {
    name: `${copy.markerPrefix} ${position} ${steps[position - 1]?.title}`,
  })
}

const button = (name: string) => screen.getByRole('button', { name })

function setVisibility(state: DocumentVisibilityState) {
  Object.defineProperty(document, 'visibilityState', { configurable: true, value: state })
  act(() => {
    document.dispatchEvent(new Event('visibilitychange'))
  })
}

function preferReducedMotion() {
  vi.stubGlobal(
    'matchMedia',
    vi.fn<(query: string) => object>((query) => ({
      matches: query.includes('reduce'),
      addEventListener: vi.fn<() => void>(),
      removeEventListener: vi.fn<() => void>(),
    })),
  )
}

// Fake timers for the auto-advance; RTL's async helpers (and so user-event) wait on real timers,
// so these tests use fireEvent, and the keyboard test switches back to real timers.
beforeEach(() => {
  vi.useFakeTimers()
})

afterEach(() => {
  Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'visible' })
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('WelcomeTour', () => {
  it('shows the steps as labelled slides with Pause, Previous, Next and one marker each', () => {
    renderTour()

    expect(screen.getByRole('region', { name: copy.title })).toHaveAttribute(
      'aria-roledescription',
      copy.roleDescription,
    )
    const slides = screen.getAllByRole('group', { name: /de 4$/ })
    expect(slides.map((slide) => slide.getAttribute('aria-label'))).toEqual([
      '1 de 4',
      '2 de 4',
      '3 de 4',
      '4 de 4',
    ])
    expect(slides[0]).toHaveAttribute('aria-roledescription', copy.slideRoleDescription)
    expect(button(copy.pause)).not.toHaveAttribute('aria-pressed')
    expect(button(copy.previous)).toBeDisabled()
    expect(button(copy.next)).toBeEnabled()
    expect(marker(1)).toHaveAttribute('aria-current', 'step')
    expect(marker(2)).not.toHaveAttribute('aria-current')
  })

  it('advances every 6 s, keeps the current illustration live and wraps to the first step', () => {
    renderTour()
    expect(screen.getAllByText('en vivo')).toHaveLength(1)

    advance(ADVANCE_INTERVAL_MS - 1)
    expect(marker(1)).toHaveAttribute('aria-current', 'step')
    advance(1)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
    expect(marker(1)).not.toHaveAttribute('aria-current')
    advance(ADVANCE_INTERVAL_MS)
    advance(ADVANCE_INTERVAL_MS)
    expect(marker(4)).toHaveAttribute('aria-current', 'step')
    expect(button(copy.next)).toBeDisabled()
    advance(ADVANCE_INTERVAL_MS)
    expect(marker(1)).toHaveAttribute('aria-current', 'step')
  })

  it('pauses and plays again with the button, keeping the time already spent', () => {
    renderTour()
    advance(4000)

    fireEvent.click(button(copy.pause))
    expect(button(copy.play)).toBeVisible()
    expect(screen.queryAllByText('en vivo')).toHaveLength(0)
    advance(ADVANCE_INTERVAL_MS * 3)
    expect(marker(1)).toHaveAttribute('aria-current', 'step')

    fireEvent.click(button(copy.play))
    expect(button(copy.pause)).toBeVisible()
    advance(ADVANCE_INTERVAL_MS - 4000)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
  })

  it('stops advancing once the person picks a step', () => {
    renderTour()

    fireEvent.click(marker(3))
    expect(marker(3)).toHaveAttribute('aria-current', 'step')
    expect(button(copy.play)).toBeVisible()
    advance(ADVANCE_INTERVAL_MS * 2)
    expect(marker(3)).toHaveAttribute('aria-current', 'step')
  })

  it('waits while the focus is inside, and goes on once it leaves', () => {
    renderTour()

    act(() => button(copy.next).focus())
    advance(ADVANCE_INTERVAL_MS * 2)
    expect(marker(1)).toHaveAttribute('aria-current', 'step')
    expect(button(copy.pause)).toBeVisible()

    act(() => button(copy.next).blur())
    advance(ADVANCE_INTERVAL_MS)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
  })

  it('keeps going while only the Pause button has the focus', () => {
    renderTour()

    act(() => button(copy.pause).focus())
    advance(ADVANCE_INTERVAL_MS)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
  })

  it('waits while the mouse rests on the slides', () => {
    renderTour()
    const track = screen.getByRole('group', { name: copy.trackLabel })

    fireEvent.pointerEnter(track, { pointerType: 'mouse' })
    advance(ADVANCE_INTERVAL_MS * 2)
    expect(marker(1)).toHaveAttribute('aria-current', 'step')
    fireEvent.pointerLeave(track, { pointerType: 'mouse' })
    advance(ADVANCE_INTERVAL_MS)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
  })

  it('pauses while the page is hidden and resumes where it was', () => {
    renderTour()
    advance(4000)

    setVisibility('hidden')
    advance(ADVANCE_INTERVAL_MS * 3)
    expect(marker(1)).toHaveAttribute('aria-current', 'step')
    expect(screen.getByRole('region', { name: copy.title })).toHaveAttribute(
      'data-motion',
      'paused',
    )

    setVisibility('visible')
    advance(ADVANCE_INTERVAL_MS - 4000)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
  })

  it('starts advancing only once it scrolls into view, and waits again when it leaves', () => {
    const observed: ((entries: { isIntersecting: boolean }[]) => void)[] = []
    vi.stubGlobal(
      'IntersectionObserver',
      class {
        constructor(callback: (entries: { isIntersecting: boolean }[]) => void) {
          observed.push(callback)
        }
        observe() {}
        disconnect() {}
      },
    )
    const report = (isIntersecting: boolean) => act(() => observed.at(-1)?.([{ isIntersecting }]))
    renderTour()

    advance(ADVANCE_INTERVAL_MS * 2)
    expect(marker(1)).toHaveAttribute('aria-current', 'step')
    expect(button(copy.pause)).toBeVisible()
    expect(screen.queryAllByText('en vivo')).toHaveLength(0)

    report(true)
    advance(ADVANCE_INTERVAL_MS)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')

    report(false)
    advance(ADVANCE_INTERVAL_MS * 2)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
  })

  it('stays still with reduced motion until the person presses Play', () => {
    preferReducedMotion()
    const { container } = renderTour()

    expect(button(copy.play)).toBeVisible()
    expect(container.querySelector('.welcome-progress')).toBeNull()
    expect(screen.queryAllByText('en vivo')).toHaveLength(0)
    advance(ADVANCE_INTERVAL_MS * 3)
    expect(marker(1)).toHaveAttribute('aria-current', 'step')

    fireEvent.click(button(copy.play))
    advance(ADVANCE_INTERVAL_MS)
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
  })

  it('works from the keyboard: Next, Previous, the markers and the slides', async () => {
    vi.useRealTimers()
    const user = userEvent.setup()
    renderTour()

    await user.tab()
    expect(button(copy.pause)).toHaveFocus()
    await user.tab()
    expect(button(copy.next)).toHaveFocus()
    await user.keyboard('{Enter}')
    expect(marker(2)).toHaveAttribute('aria-current', 'step')
    expect(button(copy.play)).toBeVisible()

    await user.keyboard('{Enter}{Enter}')
    expect(marker(4)).toHaveAttribute('aria-current', 'step')
    // Next is disabled now: the focus moves to Previous instead of getting lost.
    expect(button(copy.next)).toBeDisabled()
    expect(button(copy.previous)).toHaveFocus()
    await user.keyboard(' ')
    expect(marker(3)).toHaveAttribute('aria-current', 'step')

    await user.tab()
    await user.tab()
    expect(marker(1)).toHaveFocus()
    await user.keyboard('{Enter}')
    expect(marker(1)).toHaveAttribute('aria-current', 'step')
    expect(button(copy.previous)).toBeDisabled()
    await user.tab({ shift: true })
    expect(button(copy.next)).toHaveFocus()
    for (let index = 0; index < 5; index += 1) await user.tab()
    expect(screen.getByRole('group', { name: copy.trackLabel })).toHaveFocus()
  })
})
