import { describe, expect, it } from 'vitest'

import {
  formatCurrency,
  formatDate,
  formatDateTime,
  formatDay,
  formatPrice,
  formatTime,
} from './format'

// Intl separates some parts with non-breaking spaces.
const normalize = (value: string) => value.replace(/\s/g, ' ')

describe('format', () => {
  it('formats dates in Buenos Aires time', () => {
    expect(normalize(formatDate('2026-12-01T15:30:00Z'))).toBe('1 de dic de 2026')
    // 01:00 UTC is still the previous day in Buenos Aires (UTC-3).
    expect(normalize(formatDate('2026-12-02T01:00:00Z'))).toBe('1 de dic de 2026')
  })

  it('formats a club day without shifting it to another time zone', () => {
    expect(normalize(formatDay('2026-12-02'))).toBe('2 dic')
    expect(normalize(formatDay('2026-01-01'))).toBe('1 ene')
  })

  it('formats date and time with a 24-hour clock', () => {
    expect(normalize(formatDateTime('2026-12-02T01:00:00Z'))).toBe('1 de dic de 2026, 22:00')
  })

  it('formats a live clock time with seconds in Buenos Aires time', () => {
    expect(formatTime(Date.parse('2026-12-02T01:02:03Z'))).toBe('22:02:03')
  })

  it('rejects invalid dates', () => {
    expect(() => formatDate('no es una fecha')).toThrow(RangeError)
  })

  it('formats amounts in Argentine pesos', () => {
    expect(normalize(formatCurrency(1500.5))).toBe('$ 1.500,50')
    expect(normalize(formatCurrency(0))).toBe('$ 0,00')
  })

  it('formats plan prices in whole pesos', () => {
    expect(normalize(formatPrice(5900))).toBe('$ 5.900')
    expect(normalize(formatPrice(13000))).toBe('$ 13.000')
  })
})
