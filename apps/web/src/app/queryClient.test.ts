import { describe, expect, it } from 'vitest'

import { ApiError } from '@/services/http'

import { shouldRetry } from './queryClient'

const apiError = (status: number) => new ApiError({ status, code: 'any', errors: [] })

describe('shouldRetry', () => {
  it('retries a server or network failure once', () => {
    expect(shouldRetry(0, apiError(503))).toBe(true)
    expect(shouldRetry(0, apiError(0))).toBe(true)
    expect(shouldRetry(1, apiError(503))).toBe(false)
  })

  it('never retries a client error', () => {
    expect(shouldRetry(0, apiError(404))).toBe(false)
    expect(shouldRetry(0, apiError(401))).toBe(false)
  })

  it('retries unknown errors once', () => {
    expect(shouldRetry(0, new Error('boom'))).toBe(true)
  })
})
