import { promotionCopy } from '@/data/es-AR/promotion'
import { dateInputValue, endOfDayIso, shiftDate } from '@/lib/dates'
import {
  PROMOTION_LIMITS,
  type OwnPromotionResponse,
  type PromotionRequest,
  type RedemptionLimit,
} from '@/services/api-types'
import { ApiError } from '@/services/http'

const form = promotionCopy.form
const { titleMin, titleMax, descriptionMax } = PROMOTION_LIMITS

export interface PromotionFormValues {
  title: string
  description: string
  // The last day of the promotion (YYYY-MM-DD, club time); it ends at the end of that day.
  expiresOn: string
  // How often each member may redeem it (spec 21).
  redemptionLimit: RedemptionLimit
}

export type PromotionFormField = keyof PromotionFormValues | 'image'
export type PromotionFormErrors = Partial<Record<PromotionFormField, string>>

export function emptyPromotionForm(): PromotionFormValues {
  return { title: '', description: '', expiresOn: '', redemptionLimit: 'NONE' }
}

export function promotionFormFrom(promotion: OwnPromotionResponse): PromotionFormValues {
  const { title, description, expiresAt, redemptionLimit } = promotion
  return { title, description, expiresOn: dateInputValue(expiresAt), redemptionLimit }
}

// From today to one year minus a day, so the end of the last day is within a year (club-api).
export function expiryRange(now: number): { min: string; max: string } {
  const today = dateInputValue(now)
  return { min: today, max: shiftDate(today, { years: 1, days: -1 }) }
}

interface ValidationContext {
  now: number
  // A new promotion needs a photo; an edit keeps the current one unless another is chosen.
  imageRequired: boolean
  hasImage: boolean
}

function fieldErrors(values: PromotionFormValues, context: ValidationContext): PromotionFormErrors {
  const errors: PromotionFormErrors = {}
  const title = values.title.trim()
  const { min, max } = expiryRange(context.now)
  if (title.length < titleMin || title.length > titleMax) errors.title = form.titleInvalid
  if (values.description.trim().length > descriptionMax) {
    errors.description = form.descriptionInvalid
  }
  // YYYY-MM-DD strings compare in date order.
  if (!values.expiresOn || values.expiresOn < min || values.expiresOn > max) {
    errors.expiresOn = form.expiresAtInvalid
  }
  if (context.imageRequired && !context.hasImage) errors.image = form.imageRequired
  return errors
}

// The same limits as club-api (PromotionRequestValidator), checked before submitting.
export function validatePromotionForm(
  values: PromotionFormValues,
  context: ValidationContext,
): { ok: true; body: PromotionRequest } | { ok: false; errors: PromotionFormErrors } {
  const errors = fieldErrors(values, context)
  if (Object.keys(errors).length > 0) return { ok: false, errors }
  return {
    ok: true,
    body: {
      title: values.title.trim(),
      description: values.description.trim(),
      expiresAt: endOfDayIso(values.expiresOn),
      redemptionLimit: values.redemptionLimit,
    },
  }
}

const serverMessages: Record<string, keyof PromotionFormValues> = {
  title: 'title',
  description: 'description',
  expiresAt: 'expiresOn',
  redemptionLimit: 'redemptionLimit',
}

const fieldMessages: Record<keyof PromotionFormValues, string> = {
  title: form.titleInvalid,
  description: form.descriptionInvalid,
  expiresOn: form.expiresAtInvalid,
  redemptionLimit: form.redemptionLimitInvalid,
}

// A 400 from the API, on the fields it names.
export function serverFieldErrors(error: unknown): PromotionFormErrors {
  if (!(error instanceof ApiError) || error.status !== 400) return {}
  const errors: PromotionFormErrors = {}
  for (const { field } of error.errors) {
    const name = field ? serverMessages[field] : undefined
    if (name) errors[name] = fieldMessages[name]
  }
  return errors
}
