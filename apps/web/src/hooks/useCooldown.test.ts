import { act, renderHook } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { useCooldown } from './useCooldown'

describe('useCooldown', () => {
  afterEach(() => vi.useRealTimers())

  it('counts down one second at a time and stops at zero', () => {
    vi.useFakeTimers()
    const { result } = renderHook(() => useCooldown())

    act(() => result.current.start(2))
    expect(result.current.remaining).toBe(2)
    act(() => vi.advanceTimersByTime(1000))
    expect(result.current.remaining).toBe(1)
    act(() => vi.advanceTimersByTime(1000))
    expect(result.current.remaining).toBe(0)
    act(() => vi.advanceTimersByTime(5000))
    expect(result.current.remaining).toBe(0)
  })
})
