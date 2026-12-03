import { describe, expect, it } from 'vitest'

import { credentialCopy } from './credential'
import { landing } from './landing'
import { redemptionCopy } from './redemption'

// The demo's screens repeat a few strings of the real ones instead of importing them, so the
// landing doesn't load the counter's whole copy. They must stay the same.
describe('landing demo copy', () => {
  it('matches the real credential and counter screens', () => {
    const { member, counter } = landing.demo

    expect(member.wordsLabel).toBe(credentialCopy.wordsLabel)
    expect(counter.scanTitle).toBe(redemptionCopy.counter.scanTitle)
    expect(counter.verify).toBe(redemptionCopy.counter.verify)
    expect(counter.wordsEmpty).toBe(redemptionCopy.counter.wordsInvalid)
    expect(counter.successTitle).toBe(redemptionCopy.result.successTitle)
    expect(counter.time('10:30')).toBe(redemptionCopy.result.time('10:30'))
  })
})
