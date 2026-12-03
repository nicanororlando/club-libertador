import { businessCopy } from '@/data/es-AR/business'
import {
  BUSINESS_DAYS,
  BUSINESS_LIMITS,
  type BusinessDay,
  type BusinessRequest,
  type BusinessResponse,
} from '@/services/api-types'
import { ApiError } from '@/services/http'

const form = businessCopy.form
const { nameMin, nameMax, addressMax, phoneMax, phonePattern, hoursMax } = BUSINESS_LIMITS

export interface DayHours {
  closed: boolean
  text: string
}

export interface BusinessFormValues {
  name: string
  categoryId: string
  address: string
  phone: string
  hours: Record<BusinessDay, DayHours>
}

export type BusinessFormField = 'name' | 'categoryId' | 'address' | 'phone' | 'hours'
export type BusinessFormErrors = Partial<Record<BusinessFormField | BusinessDay, string>>

function hoursFrom(hours: Partial<Record<string, string>>): Record<BusinessDay, DayHours> {
  const entries = BUSINESS_DAYS.map((day) => {
    const text = hours[day]
    return [day, { closed: text === undefined, text: text ?? '' }] as const
  })
  return Object.fromEntries(entries) as Record<BusinessDay, DayHours>
}

// A new business starts with every day open and its hours to fill in.
export function emptyBusinessForm(): BusinessFormValues {
  const open = Object.fromEntries(BUSINESS_DAYS.map((day) => [day, '']))
  return { name: '', categoryId: '', address: '', phone: '', hours: hoursFrom(open) }
}

// The saved profile; a day missing from `hours` is closed.
export function businessFormFrom(business: BusinessResponse): BusinessFormValues {
  const { name, categoryId, address, phone, hours } = business
  return { name, categoryId, address, phone, hours: hoursFrom(hours) }
}

function lengthWithin(value: string, min: number, max: number): boolean {
  return value.length >= min && value.length <= max
}

function fieldErrors(values: BusinessFormValues): BusinessFormErrors {
  const phone = values.phone.trim()
  const errors: BusinessFormErrors = {}
  if (!lengthWithin(values.name.trim(), nameMin, nameMax)) errors.name = form.nameInvalid
  if (values.categoryId === '') errors.categoryId = form.categoryInvalid
  if (!lengthWithin(values.address.trim(), 1, addressMax)) errors.address = form.addressInvalid
  if (!lengthWithin(phone, 1, phoneMax) || !phonePattern.test(phone)) {
    errors.phone = form.phoneInvalid
  }
  for (const day of BUSINESS_DAYS) {
    const { closed, text } = values.hours[day]
    if (!closed && !lengthWithin(text.trim(), 1, hoursMax)) errors[day] = form.hoursInvalid
  }
  return errors
}

function requestFrom(values: BusinessFormValues): BusinessRequest {
  const open = BUSINESS_DAYS.filter((day) => !values.hours[day].closed)
  return {
    name: values.name.trim(),
    categoryId: values.categoryId,
    address: values.address.trim(),
    phone: values.phone.trim(),
    hours: Object.fromEntries(open.map((day) => [day, values.hours[day].text.trim()])),
  }
}

// The same limits as club-api (BusinessRequestValidator), checked before submitting.
export function validateBusinessForm(
  values: BusinessFormValues,
): { ok: true; body: BusinessRequest } | { ok: false; errors: BusinessFormErrors } {
  const errors = fieldErrors(values)
  return Object.keys(errors).length === 0
    ? { ok: true, body: requestFrom(values) }
    : { ok: false, errors }
}

const serverMessages: Record<Exclude<BusinessFormField, 'hours'>, string> = {
  name: form.nameInvalid,
  categoryId: form.categoryInvalid,
  address: form.addressInvalid,
  phone: form.phoneInvalid,
}

function isServerField(field: string): field is keyof typeof serverMessages {
  return field in serverMessages
}

// A 400 from the API, on the fields it names (`hours[...]` on the hours as a whole).
export function serverFieldErrors(error: unknown): BusinessFormErrors {
  if (!(error instanceof ApiError) || error.status !== 400) return {}
  const errors: BusinessFormErrors = {}
  for (const { field } of error.errors) {
    if (!field) continue
    if (field.startsWith('hours')) errors.hours = form.hoursServer
    else if (isServerField(field)) errors[field] = serverMessages[field]
  }
  return errors
}
