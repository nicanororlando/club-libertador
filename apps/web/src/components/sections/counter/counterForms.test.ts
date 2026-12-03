import { describe, expect, it } from 'vitest'

import { redemptionCopy } from '@/data/es-AR/redemption'

import { validatePairing, wordsFrom } from './counterForms'

describe('wordsFrom', () => {
  it('takes both words from either field, lowercase', () => {
    expect(wordsFrom('Manzana Dorada', '')).toEqual(['manzana', 'dorada'])
    expect(wordsFrom('', ' río  SERENO ')).toEqual(['río', 'sereno'])
  })

  it('needs exactly two words', () => {
    expect(wordsFrom('manzana', '')).toBeNull()
    expect(wordsFrom('manzana dorada', 'veloz')).toBeNull()
  })
})

describe('validatePairing', () => {
  it('accepts eight code characters with or without the dash', () => {
    expect(validatePairing('k7qm-2xrd', 'Caja 1')).toEqual({})
    expect(validatePairing('K7QM 2XRD', 'Caja 1')).toEqual({})
  })

  it('rejects a short code and a name outside 2–40 characters', () => {
    expect(validatePairing('K7QM-2XR', ' C ')).toEqual({
      code: redemptionCopy.pairing.codeInvalid,
      name: redemptionCopy.pairing.nameInvalid,
    })
    expect(validatePairing('K7QM2XRD', 'x'.repeat(41)).name).toBe(
      redemptionCopy.pairing.nameInvalid,
    )
  })
})
