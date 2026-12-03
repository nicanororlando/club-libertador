import { describe, expect, it } from 'vitest'

import { promotionCopy } from '@/data/es-AR/promotion'
import { ApiError } from '@/services/http'

import { promotionErrorMessage } from './promotionErrors'

const errors = promotionCopy.errors

function apiError(status: number, code: string) {
  return new ApiError({ status, code, errors: [] })
}

describe('promotionErrorMessage', () => {
  it.each([
    [apiError(409, 'promotion_already_active'), errors.promotion_already_active],
    [apiError(0, 'network_error'), errors.network_error],
    [apiError(413, 'unknown_error'), errors.payload_too_large],
    [apiError(429, 'rate_limited'), errors.rate_limited],
    [apiError(400, 'validation_failed'), promotionCopy.form.validation],
    [apiError(403, 'subscription_required'), errors.business_plan_required],
    [apiError(500, 'server_error'), errors.default],
    [new Error('boom'), errors.default],
  ])('explains %o', (error, message) => {
    expect(promotionErrorMessage(error)).toBe(message)
  })
})
