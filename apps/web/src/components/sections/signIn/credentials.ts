import { signInCopy } from '@/data/es-AR/signIn'
import { DEV_AUTH_LIMITS } from '@/services/api-types'
import { ApiError } from '@/services/http'

export type CredentialsMode = 'signIn' | 'signUp'

export interface CredentialsValues {
  name: string
  email: string
  password: string
}

export type CredentialsField = keyof CredentialsValues
export type CredentialsErrors = Partial<Record<CredentialsField, string>>

const copy = signInCopy.validation
const emailPattern = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

function nameError(name: string): string | undefined {
  if (name === '') return copy.nameRequired
  if (name.length > DEV_AUTH_LIMITS.nameMax) return copy.nameTooLong
  return undefined
}

function emailError(email: string): string | undefined {
  if (email === '') return copy.emailRequired
  if (email.length > DEV_AUTH_LIMITS.emailMax || !emailPattern.test(email)) {
    return copy.emailInvalid
  }
  return undefined
}

function passwordError(password: string, mode: CredentialsMode): string | undefined {
  if (password === '') return copy.passwordRequired
  const { passwordMin, passwordMax } = DEV_AUTH_LIMITS
  if (mode === 'signUp' && (password.length < passwordMin || password.length > passwordMax)) {
    return copy.passwordLength
  }
  return undefined
}

// Field errors in form order, so the first one can take the focus.
export function validateCredentials(
  values: CredentialsValues,
  mode: CredentialsMode,
): CredentialsErrors {
  const errors: CredentialsErrors = {}
  const name = mode === 'signUp' ? nameError(values.name.trim()) : undefined
  const email = emailError(values.email.trim())
  const password = passwordError(values.password, mode)
  if (name) errors.name = name
  if (email) errors.email = email
  if (password) errors.password = password
  return errors
}

export function credentialsErrorMessage(error: unknown): string {
  const errors = signInCopy.errors
  if (!(error instanceof ApiError)) return errors.default
  if (error.code === 'invalid_credentials') return errors.invalid_credentials
  if (error.code === 'email_taken') return errors.email_taken
  if (error.status === 429) return errors.rate_limited
  if (error.status === 400) return errors.validation
  return errors.default
}
