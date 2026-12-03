import { useState } from 'react'

import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { promotionCopy } from '@/data/es-AR/promotion'
import { cn } from '@/lib/cn'
import { formatDate } from '@/lib/format'
import type { BusinessResponse, OwnPromotionResponse } from '@/services/api-types'

import { promotionErrorMessage } from './promotionErrors'
import { emptyPromotionForm, promotionFormFrom } from './promotionFormValues'
import { PromotionForm } from './PromotionForm'
import { PromotionOverview } from './PromotionOverview'
import type { PromotionSaved } from './usePromotion'

const copy = promotionCopy

type Mode = 'view' | 'create' | 'edit'

interface EmptyPromotionProps {
  ended: OwnPromotionResponse | null
  editable: boolean
  onCreate: () => void
}

function EmptyPromotion({ ended, editable, onCreate }: EmptyPromotionProps) {
  return (
    <Card className="flex flex-col items-start gap-4">
      <Heading level={4} as="h2">
        {copy.empty.title}
      </Heading>
      {ended && <p className="text-ink-muted">{copy.empty.ended(formatDate(ended.expiresAt))}</p>}
      <p className="text-ink-muted">{copy.empty.description}</p>
      {editable && <Button onClick={onCreate}>{copy.empty.action}</Button>}
    </Card>
  )
}

// What the owner reads after saving: published or saved, or why the photo didn't upload.
function savedMessage(mode: Mode, { imageError }: PromotionSaved): string {
  if (imageError) return `${copy.upload.imageFailed} ${promotionErrorMessage(imageError)}`
  return mode === 'create' ? copy.upload.published : copy.upload.saved
}

interface PromotionManagerProps {
  business: BusinessResponse
  // The active promotion, the most recent ended one, or null.
  promotion: OwnPromotionResponse | null
}

// The owner's promotion: one active per business (DEC-001), so the page either shows it (edit,
// delete) or offers to create one; a suspended business only reads.
export function PromotionManager({ business, promotion }: PromotionManagerProps) {
  const [mode, setMode] = useState<Mode>('view')
  const [notice, setNotice] = useState('')
  const editable = business.status === 'ACTIVE'
  const active = promotion?.status === 'ACTIVE' ? promotion : null

  const start = (next: Mode) => {
    setNotice('')
    setMode(next)
  }
  const finish = (message: string) => {
    setNotice(message)
    setMode('view')
  }

  return (
    <>
      {!editable && <p className="text-ink-muted">{copy.suspended}</p>}
      {/* Stays mounted (as sr-only while empty) so the message is announced. */}
      <output className={cn('block text-lead text-primary', !notice && 'sr-only')}>{notice}</output>
      {mode !== 'view' && editable ? (
        <PromotionForm
          mode={mode}
          initial={mode === 'edit' && active ? promotionFormFrom(active) : emptyPromotionForm()}
          currentImageUrl={mode === 'edit' ? (active?.imageUrl ?? null) : null}
          business={business}
          onSaved={(saved) => finish(savedMessage(mode, saved))}
          onCancel={() => start('view')}
        />
      ) : active ? (
        <PromotionOverview
          promotion={active}
          business={business}
          editable={editable}
          onEdit={() => start('edit')}
          onDeleted={finish}
        />
      ) : (
        <EmptyPromotion
          ended={promotion?.status === 'ENDED' ? promotion : null}
          editable={editable}
          onCreate={() => start('create')}
        />
      )}
    </>
  )
}
