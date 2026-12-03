import { useState, type FormEvent } from 'react'

import { Button } from '@/components/ui/Button'
import { promotionCopy } from '@/data/es-AR/promotion'
import { useObjectUrl } from '@/hooks/useObjectUrl'
import { clock } from '@/lib/clock'
import { endOfDayIso } from '@/lib/dates'
import type { BusinessResponse } from '@/services/api-types'

import { promotionErrorMessage } from './promotionErrors'
import { PromotionFields } from './PromotionFields'
import {
  expiryRange,
  serverFieldErrors,
  validatePromotionForm,
  type PromotionFormErrors,
  type PromotionFormValues,
} from './promotionFormValues'
import { PromotionPreview } from './PromotionPreview'
import { UploadProgress } from './UploadProgress'
import { useSavePromotion, type PromotionSaved } from './usePromotion'

const form = promotionCopy.form

interface PromotionFormProps {
  mode: 'create' | 'edit'
  initial: PromotionFormValues
  currentImageUrl: string | null
  business: Pick<BusinessResponse, 'name' | 'categoryName'>
  onSaved: (saved: PromotionSaved) => void
  onCancel: () => void
}

// Writes or edits the promotion: title, description, expiry and the 16:9 photo, with a live
// preview of the member's card; saving uploads the photo with progress.
export function PromotionForm({
  mode,
  initial,
  currentImageUrl,
  business,
  onSaved,
  onCancel,
}: PromotionFormProps) {
  const [values, setValues] = useState(initial)
  const [image, setImage] = useState<Blob | null>(null)
  const [errors, setErrors] = useState<PromotionFormErrors>({})
  const save = useSavePromotion(mode)
  const [pickedUrl, setPickedUrl] = useObjectUrl()
  const imageUrl = pickedUrl ?? currentImageUrl
  const range = expiryRange(clock.now())
  const shown = { ...serverFieldErrors(save.error), ...errors }
  const pending = save.isPending
  const labels = mode === 'create' ? [form.publish, form.publishing] : [form.save, form.saving]

  const set = (field: keyof PromotionFormValues, value: string) =>
    setValues((current) => ({ ...current, [field]: value }))

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const result = validatePromotionForm(values, {
      now: clock.now(),
      imageRequired: mode === 'create',
      hasImage: image !== null || currentImageUrl !== null,
    })
    setErrors(result.ok ? {} : result.errors)
    if (result.ok) {
      save.mutate({ body: result.body, image }, { onSuccess: onSaved })
      return
    }
    const [first = ''] = Object.keys(result.errors)
    event.currentTarget.querySelector<HTMLElement>(`[name="${first}"]`)?.focus()
  }

  return (
    <form onSubmit={submit} noValidate className="grid gap-10 lg:grid-cols-5">
      <div className="flex flex-col gap-6 lg:col-span-3">
        <PromotionFields
          values={values}
          errors={shown}
          range={range}
          disabled={pending}
          onChange={set}
          onImage={(cropped) => {
            setImage(cropped)
            setPickedUrl(cropped)
          }}
        />
        {save.progress !== null && <UploadProgress fraction={save.progress} />}
        {save.isError && (
          <p role="alert" className="text-error">
            {promotionErrorMessage(save.error)}
          </p>
        )}
        <div className="flex flex-wrap gap-3">
          <Button type="submit" disabled={pending}>
            {pending ? labels[1] : labels[0]}
          </Button>
          <Button variant="outline" disabled={pending} onClick={onCancel}>
            {form.cancel}
          </Button>
        </div>
      </div>
      <div className="lg:col-span-2">
        <PromotionPreview
          promotion={{
            title: values.title.trim() || form.previewTitle,
            businessName: business.name,
            categoryName: business.categoryName,
            imageUrl,
            expiresAt: endOfDayIso(values.expiresOn || range.max),
          }}
        />
      </div>
    </form>
  )
}
