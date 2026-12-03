import { SelectField, type SelectOption } from '@/components/ui/SelectField'
import { TextAreaField } from '@/components/ui/TextAreaField'
import { TextField } from '@/components/ui/TextField'
import { promotionCopy, redemptionLimitLabels } from '@/data/es-AR/promotion'
import { PROMOTION_LIMITS, REDEMPTION_LIMITS, type RedemptionLimit } from '@/services/api-types'

import type { PromotionFormErrors, PromotionFormValues } from './promotionFormValues'
import { PromotionImageField } from './PromotionImageField'

const form = promotionCopy.form

const limitOptions: readonly SelectOption[] = REDEMPTION_LIMITS.map((limit) => ({
  value: limit,
  label: redemptionLimitLabels[limit],
}))

function isLimit(value: string): value is RedemptionLimit {
  return (REDEMPTION_LIMITS as readonly string[]).includes(value)
}

interface PromotionFieldsProps {
  values: PromotionFormValues
  errors: PromotionFormErrors
  // The dates the expiry may take (YYYY-MM-DD), from expiryRange.
  range: { min: string; max: string }
  disabled: boolean
  onChange: (field: keyof PromotionFormValues, value: string) => void
  // The cropped 16:9 photo.
  onImage: (image: Blob) => void
}

// The promotion's fields (title, description, expiry, the limit per member and the 16:9 photo),
// shared by the owner's editor and the admin dialogs.
export function PromotionFields({
  values,
  errors,
  range,
  disabled,
  onChange,
  onImage,
}: PromotionFieldsProps) {
  return (
    <>
      <TextField
        label={form.title}
        name="title"
        value={values.title}
        maxLength={PROMOTION_LIMITS.titleMax}
        hint={form.titleHint}
        error={errors.title}
        disabled={disabled}
        required
        onChange={(event) => onChange('title', event.target.value)}
      />
      <TextAreaField
        label={form.description}
        name="description"
        value={values.description}
        maxLength={PROMOTION_LIMITS.descriptionMax}
        hint={`${form.descriptionHint} ${form.descriptionCount(values.description.length)}`}
        error={errors.description}
        disabled={disabled}
        rows={5}
        onChange={(event) => onChange('description', event.target.value)}
      />
      <TextField
        label={form.expiresAt}
        name="expiresOn"
        type="date"
        value={values.expiresOn}
        min={range.min}
        max={range.max}
        hint={form.expiresAtHint}
        error={errors.expiresOn}
        disabled={disabled}
        required
        onChange={(event) => onChange('expiresOn', event.target.value)}
      />
      <SelectField
        label={form.redemptionLimit}
        name="redemptionLimit"
        options={limitOptions}
        value={values.redemptionLimit}
        hint={form.redemptionLimitHint}
        error={errors.redemptionLimit}
        disabled={disabled}
        onChange={(event) => {
          const { value } = event.target
          if (isLimit(value)) onChange('redemptionLimit', value)
        }}
      />
      <PromotionImageField error={errors.image} disabled={disabled} onChange={onImage} />
    </>
  )
}
