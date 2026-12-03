import { describe, expect, it } from 'vitest'

import { cropOutputSize } from './cropImage'
import { dateInputValue, endOfDayIso, shiftDate } from './dates'
import { promotionSrcSet } from './imageSources'

describe('cropOutputSize', () => {
  it.each([
    [1200, { width: 1200, height: 675 }],
    [3000, { width: 1600, height: 900 }],
    [533, { width: 800, height: 450 }],
    [1001, { width: 1008, height: 567 }],
  ])('crops a %i px wide area to exactly 16:9 between 800 and 1600 px', (width, expected) => {
    const size = cropOutputSize({ width })

    expect(size).toEqual(expected)
    expect(size.width * 9).toBe(size.height * 16)
  })
})

describe('promotion dates', () => {
  it('reads the calendar date in Buenos Aires time', () => {
    expect(dateInputValue('2027-03-31T02:59:59.000Z')).toBe('2027-03-30')
    expect(dateInputValue('2027-03-31T03:00:00.000Z')).toBe('2027-03-31')
  })

  it('ends a promotion at the last second of its day in Buenos Aires', () => {
    expect(endOfDayIso('2027-03-30')).toBe('2027-03-31T02:59:59.000Z')
  })

  it('shifts calendar dates across months and leap years', () => {
    expect(shiftDate('2026-12-02', { years: 1, days: -1 })).toBe('2027-12-01')
    expect(shiftDate('2028-02-29', { years: 1 })).toBe('2029-03-01')
    expect(shiftDate('2027-01-01', { days: -1 })).toBe('2026-12-31')
  })
})

describe('promotionSrcSet', () => {
  it('offers the Cloudinary image at 600 and 1200 px', () => {
    const url =
      'https://res.cloudinary.com/club/image/upload/f_auto,q_auto,w_600/clublibertador/n2a/promotions/p-1'

    expect(promotionSrcSet(url)).toBe(
      'https://res.cloudinary.com/club/image/upload/f_auto,q_auto,w_600/clublibertador/n2a/promotions/p-1 600w, ' +
        'https://res.cloudinary.com/club/image/upload/f_auto,q_auto,w_1200/clublibertador/n2a/promotions/p-1 1200w',
    )
  })

  it('has no alternatives for local images', () => {
    expect(promotionSrcSet('/api/dev/media/clublibertador/local/promotions/p-1')).toBeUndefined()
  })
})
