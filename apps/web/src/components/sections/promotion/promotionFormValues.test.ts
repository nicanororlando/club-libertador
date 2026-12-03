import { describe, expect, it } from 'vitest'

import { promotionCopy } from '@/data/es-AR/promotion'
import { ApiError } from '@/services/http'

import { expiryRange, serverFieldErrors, validatePromotionForm } from './promotionFormValues'

const form = promotionCopy.form
// 2026-12-02 12:00 in Buenos Aires.
const now = Date.parse('2026-12-02T15:00:00.000Z')
const valid = {
  title: ' 2x1 en café ',
  description: ' Todos los días ',
  expiresOn: '2027-01-31',
  redemptionLimit: 'ONCE_PER_DAY',
} as const

describe('validatePromotionForm', () => {
  it('trims the values, ends the promotion at the end of the chosen day and keeps the limit', () => {
    const result = validatePromotionForm(valid, { now, imageRequired: true, hasImage: true })

    expect(result).toEqual({
      ok: true,
      body: {
        title: '2x1 en café',
        description: 'Todos los días',
        expiresAt: '2027-02-01T02:59:59.000Z',
        redemptionLimit: 'ONCE_PER_DAY',
      },
    })
  })

  it('checks the title, the description, the expiry and the photo', () => {
    const result = validatePromotionForm(
      {
        title: 'ab',
        description: 'x'.repeat(1001),
        expiresOn: '2027-12-02',
        redemptionLimit: 'NONE',
      },
      { now, imageRequired: true, hasImage: false },
    )

    expect(result).toEqual({
      ok: false,
      errors: {
        title: form.titleInvalid,
        description: form.descriptionInvalid,
        expiresOn: form.expiresAtInvalid,
        image: form.imageRequired,
      },
    })
  })

  it('accepts from today up to a year minus a day', () => {
    expect(expiryRange(now)).toEqual({ min: '2026-12-02', max: '2027-12-01' })
    const yesterday = { ...valid, expiresOn: '2026-12-01' }
    expect(
      validatePromotionForm(yesterday, { now, imageRequired: false, hasImage: false }),
    ).toEqual({ ok: false, errors: { expiresOn: form.expiresAtInvalid } })
  })
})

describe('serverFieldErrors', () => {
  it('shows a 400 on the fields the API names', () => {
    const error = new ApiError({
      status: 400,
      code: 'validation_failed',
      errors: [
        { code: 'invalid', description: 'x', field: 'expiresAt' },
        { code: 'invalid', description: 'x', field: 'title' },
        { code: 'invalid', description: 'x', field: 'redemptionLimit' },
        { code: 'invalid', description: 'x', field: 'other' },
      ],
    })

    expect(serverFieldErrors(error)).toEqual({
      expiresOn: form.expiresAtInvalid,
      title: form.titleInvalid,
      redemptionLimit: form.redemptionLimitInvalid,
    })
    expect(serverFieldErrors(new ApiError({ status: 409, code: 'x', errors: [] }))).toEqual({})
  })
})
