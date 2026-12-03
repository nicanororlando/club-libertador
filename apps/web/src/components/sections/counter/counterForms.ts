import { redemptionCopy } from '@/data/es-AR/redemption'
import { DEVICE_LIMITS, type PairDeviceRequest } from '@/services/api-types'
import { ApiError } from '@/services/http'

const copy = redemptionCopy.pairing
const errors: Partial<Record<string, string>> = copy.errors
const CODE_LENGTH = 8

export type PairingField = keyof PairDeviceRequest

// The same checks as club-api: eight code characters (dashes and spaces ignored) and a name.
export function validatePairing(code: string, name: string): Partial<Record<PairingField, string>> {
  const invalid: Partial<Record<PairingField, string>> = {}
  if (code.replaceAll(/[\s-]/g, '').length !== CODE_LENGTH) invalid.code = copy.codeInvalid
  const trimmed = name.trim().length
  if (trimmed < DEVICE_LIMITS.nameMin || trimmed > DEVICE_LIMITS.nameMax) {
    invalid.name = copy.nameInvalid
  }
  return invalid
}

export function pairingErrorMessage(error: unknown): string {
  if (!(error instanceof ApiError)) return copy.errors.default
  const message = errors[error.code]
  if (message) return message
  return error.status === 429 ? copy.errors.rate_limited : copy.errors.default
}

// The two words, whichever field they were typed in; the API ignores case and accents.
export function wordsFrom(first: string, second: string): [string, string] | null {
  const words = `${first} ${second}`.trim().toLowerCase().split(/\s+/)
  const [noun, adjective] = words
  return words.length === 2 && noun && adjective ? [noun, adjective] : null
}
