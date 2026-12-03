import { useRef, useState } from 'react'

import {
  emptyPromotionForm,
  promotionFormFrom,
} from '@/components/sections/promotion/promotionFormValues'
import type { SavedWithImage } from '@/components/sections/promotion/usePromotion'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import type { AdminPromotionResponse } from '@/services/api-types'

import { BusinessPicker } from '../businesses/BusinessPicker'
import { adminCatalogErrorMessage } from '../catalogErrors'
import { PromotionDialogForm } from './PromotionDialogForm'
import { useCreateAdminPromotion, useUpdateAdminPromotion } from './useAdminPromotions'

const copy = adminCatalogCopy.promotionDialog
const businessField = 'businessId'

interface DialogProps {
  onClose: () => void
  onSaved: (message: string) => void
}

function savedMessage(done: string, { imageError }: SavedWithImage<unknown>): string {
  return imageError ? `${copy.imageFailed} ${adminCatalogErrorMessage(imageError)}` : done
}

// Publishes a promotion on behalf of an active business. It is rendered only while open.
export function CreatePromotionDialog({ onClose, onSaved }: DialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const [businessId, setBusinessId] = useState<string>()
  const [businessMissing, setBusinessMissing] = useState(false)
  const save = useCreateAdminPromotion()
  useOpenOnMount(dialogRef)

  return (
    <PromotionDialogForm
      dialogRef={dialogRef}
      title={copy.createTitle}
      description={copy.createDescription}
      initial={emptyPromotionForm()}
      currentImageUrl={null}
      submitLabel={copy.publish}
      pendingLabel={copy.publishing}
      pending={save.isPending}
      progress={save.progress}
      error={save.error}
      extraFields={
        <BusinessPicker
          label={copy.business}
          name={businessField}
          placeholder={adminCatalogCopy.businessPicker.placeholder}
          status="ACTIVE"
          value={businessId}
          required
          error={businessMissing ? adminCatalogCopy.businessPicker.required : undefined}
          onChange={(id) => {
            setBusinessId(id)
            setBusinessMissing(false)
          }}
        />
      }
      checkExtraFields={() => {
        setBusinessMissing(!businessId)
        return businessId ? undefined : businessField
      }}
      onClose={onClose}
      onSubmit={({ body, image }) => {
        if (!businessId) return
        save.mutate(
          { body: { ...body, businessId }, image },
          {
            onSuccess: (saved) => {
              dialogRef.current?.close()
              onSaved(savedMessage(copy.published, saved))
            },
          },
        )
      }}
    />
  )
}

interface EditPromotionDialogProps extends DialogProps {
  promotion: AdminPromotionResponse
}

// Edits any business's current promotion; its owner then sees "Editada por la administración".
export function EditPromotionDialog({ promotion, onClose, onSaved }: EditPromotionDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const save = useUpdateAdminPromotion(promotion.id)
  useOpenOnMount(dialogRef)

  return (
    <PromotionDialogForm
      dialogRef={dialogRef}
      title={copy.editTitle(promotion.title)}
      description={promotion.businessName}
      initial={promotionFormFrom(promotion)}
      currentImageUrl={promotion.imageUrl}
      submitLabel={copy.save}
      pendingLabel={copy.saving}
      pending={save.isPending}
      progress={save.progress}
      error={save.error}
      onClose={onClose}
      onSubmit={(submission) =>
        save.mutate(submission, {
          onSuccess: (saved) => {
            dialogRef.current?.close()
            onSaved(savedMessage(copy.saved, saved))
          },
        })
      }
    />
  )
}
