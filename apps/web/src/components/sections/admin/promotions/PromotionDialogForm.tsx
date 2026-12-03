import { useId, useState, type FormEvent, type ReactNode, type RefObject } from 'react'

import { PromotionFields } from '@/components/sections/promotion/PromotionFields'
import {
  expiryRange,
  serverFieldErrors,
  validatePromotionForm,
  type PromotionFormErrors,
  type PromotionFormValues,
} from '@/components/sections/promotion/promotionFormValues'
import { UploadProgress } from '@/components/sections/promotion/UploadProgress'
import type { PromotionSubmission } from '@/components/sections/promotion/usePromotion'
import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { useObjectUrl } from '@/hooks/useObjectUrl'
import { clock } from '@/lib/clock'

import { adminCatalogErrorMessage } from '../catalogErrors'

const copy = adminCatalogCopy.promotionDialog

interface PromotionDialogFormProps {
  dialogRef: RefObject<HTMLDialogElement | null>
  title: string
  description?: string
  initial: PromotionFormValues
  // The saved photo, shown until another is chosen.
  currentImageUrl: string | null
  submitLabel: string
  pendingLabel: string
  pending: boolean
  // The photo's upload progress (0–1) while it uploads.
  progress: number | null
  // The last failed save, shown on its fields (400) or above the buttons.
  error: unknown
  // Fields before the promotion's own (the business picker of a new promotion).
  extraFields?: ReactNode
  // Checks the extra fields; answers the name of the first invalid one.
  checkExtraFields?: () => string | undefined
  onClose: () => void
  onSubmit: (submission: PromotionSubmission) => void
}

// The admins' promotion form in a modal dialog: the owner's fields (photo optional) plus extras.
export function PromotionDialogForm({
  dialogRef,
  title,
  description,
  initial,
  currentImageUrl,
  submitLabel,
  pendingLabel,
  pending,
  progress,
  error,
  extraFields,
  checkExtraFields,
  onClose,
  onSubmit,
}: PromotionDialogFormProps) {
  const titleId = useId()
  const [values, setValues] = useState(initial)
  const [image, setImage] = useState<Blob | null>(null)
  const [errors, setErrors] = useState<PromotionFormErrors>({})
  const [pickedUrl, setPickedUrl] = useObjectUrl()
  const imageUrl = pickedUrl ?? currentImageUrl
  const range = expiryRange(clock.now())
  const shown = { ...serverFieldErrors(error), ...errors }

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const result = validatePromotionForm(values, {
      now: clock.now(),
      imageRequired: false,
      hasImage: image !== null,
    })
    const invalidExtra = checkExtraFields?.()
    setErrors(result.ok ? {} : result.errors)
    if (result.ok && !invalidExtra) {
      onSubmit({ body: result.body, image })
      return
    }
    const first = invalidExtra ?? (result.ok ? '' : Object.keys(result.errors)[0])
    event.currentTarget.querySelector<HTMLElement>(`[name="${first}"]`)?.focus()
  }

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      onClose={onClose}
      className="m-auto w-full max-w-2xl modal-dialog rounded-card bg-surface p-6 text-ink shadow-panel"
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-6">
        <Heading level={3} as="h1" id={titleId} className="break-words">
          {title}
        </Heading>
        {description && <p className="text-ink-muted">{description}</p>}
        {extraFields}
        <PromotionFields
          values={values}
          errors={shown}
          range={range}
          disabled={pending}
          onChange={(field, value) => setValues((current) => ({ ...current, [field]: value }))}
          onImage={(cropped) => {
            setImage(cropped)
            setPickedUrl(cropped)
          }}
        />
        {imageUrl && (
          <img
            src={imageUrl}
            alt={copy.imagePreview}
            width={1200}
            height={675}
            className="aspect-video w-full max-w-sm rounded-card bg-surface-muted object-cover"
          />
        )}
        {progress !== null && <UploadProgress fraction={progress} />}
        {Boolean(error) && (
          <p role="alert" className="text-error">
            {adminCatalogErrorMessage(error)}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button type="submit" disabled={pending}>
            {pending ? pendingLabel : submitLabel}
          </Button>
          <Button
            variant="outline"
            data-autofocus
            disabled={pending}
            onClick={() => dialogRef.current?.close()}
          >
            {copy.cancel}
          </Button>
        </div>
      </form>
    </dialog>
  )
}
