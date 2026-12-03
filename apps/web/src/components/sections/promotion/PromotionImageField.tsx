import { lazy, Suspense, useId, useState, type ChangeEvent } from 'react'
import { ErrorBoundary } from 'react-error-boundary'

import { PageLoading } from '@/components/layout/PageLoading'
import { promotionCopy } from '@/data/es-AR/promotion'
import { useObjectUrl } from '@/hooks/useObjectUrl'
import { imageSize } from '@/lib/cropImage'
import { PROMOTION_IMAGE } from '@/services/api-types'
import { reportError } from '@/services/telemetry'

const ImageCropper = lazy(() => import('./ImageCropper'))

const form = promotionCopy.form
const acceptedTypes: readonly string[] = PROMOTION_IMAGE.types

// Why a picked file can't be cropped: not a JPG/PNG/WebP, unreadable, or too narrow.
async function checkPhoto(file: File): Promise<string> {
  if (!acceptedTypes.includes(file.type)) return form.imageType
  const url = URL.createObjectURL(file)
  try {
    const { width } = await imageSize(url)
    return width < PROMOTION_IMAGE.minWidth ? form.imageTooSmall : ''
  } catch {
    return form.imageUnreadable
  } finally {
    URL.revokeObjectURL(url)
  }
}

interface PromotionImageFieldProps {
  // The form's error for the photo (for example a missing photo).
  error?: string
  disabled?: boolean
  onChange: (image: Blob) => void
}

// Picks a photo and crops it to 16:9 in the browser; the parent gets the cropped JPEG.
export function PromotionImageField({
  error,
  disabled = false,
  onChange,
}: PromotionImageFieldProps) {
  const id = useId()
  const [pickError, setPickError] = useState('')
  const [cropSource, setCropFile] = useObjectUrl()
  const shownError = pickError || error

  const pick = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0]
    // Lets the same file be picked again after cancelling.
    event.target.value = ''
    if (!file) return
    setCropFile(null)
    const problem = await checkPhoto(file)
    setPickError(problem)
    if (!problem) setCropFile(file)
  }

  return (
    <div className="flex flex-col gap-2">
      <label htmlFor={id} className="font-medium text-ink">
        {form.image}
      </label>
      <input
        id={id}
        name="image"
        type="file"
        accept={PROMOTION_IMAGE.types.join(',')}
        disabled={disabled}
        aria-invalid={shownError ? true : undefined}
        aria-describedby={`${id}-hint${shownError ? ` ${id}-error` : ''}`}
        onChange={(event) => void pick(event)}
        className="text-ink file:mr-4 file:min-h-11 file:rounded-control file:border file:border-border-strong file:bg-surface file:px-4 file:text-button file:text-ink"
      />
      <p id={`${id}-hint`} className="text-ink-subtle">
        {form.imageHint}
      </p>
      {shownError && (
        <p id={`${id}-error`} className="text-error">
          {shownError}
        </p>
      )}
      {cropSource && (
        <ErrorBoundary
          onError={(cropperError) => reportError(cropperError, { boundary: 'imageCropper' })}
          fallback={
            <p role="alert" className="text-error">
              {promotionCopy.crop.loadFailed}
            </p>
          }
        >
          <Suspense fallback={<PageLoading />}>
            <ImageCropper
              src={cropSource}
              onCancel={() => setCropFile(null)}
              onCropped={(image) => {
                setCropFile(null)
                onChange(image)
              }}
            />
          </Suspense>
        </ErrorBoundary>
      )}
    </div>
  )
}
