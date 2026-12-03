import { useState } from 'react'

import { Badge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { promotionCopy, redemptionLimitBadges } from '@/data/es-AR/promotion'
import { formatDate, formatNumber } from '@/lib/format'
import type { BusinessResponse, OwnPromotionResponse } from '@/services/api-types'

import { DeletePromotionDialog } from './DeletePromotionDialog'
import { PromotionPreview } from './PromotionPreview'

const copy = promotionCopy.active

interface PromotionOverviewProps {
  promotion: OwnPromotionResponse
  business: Pick<BusinessResponse, 'name' | 'categoryName'>
  // Edit and delete; a suspended business only sees its promotion.
  editable: boolean
  onEdit: () => void
  onDeleted: (message: string) => void
}

// The business's active promotion: the member card, its expiry and views, and the actions.
export function PromotionOverview({
  promotion,
  business,
  editable,
  onEdit,
  onDeleted,
}: PromotionOverviewProps) {
  const [deleting, setDeleting] = useState(false)
  return (
    <div className="grid gap-10 lg:grid-cols-5">
      <Card className="flex flex-col items-start gap-4 lg:col-span-3">
        <div className="flex flex-wrap gap-2">
          <Badge tone="teal">{copy.badge}</Badge>
          {promotion.redemptionLimit !== 'NONE' && (
            <Badge tone="neutral">{redemptionLimitBadges[promotion.redemptionLimit]}</Badge>
          )}
          {promotion.lastEditedByAdmin && <Badge tone="lime">{copy.editedByAdmin}</Badge>}
        </div>
        {promotion.lastEditedByAdmin && <p className="text-ink-muted">{copy.editedByAdminNote}</p>}
        <p className="text-card-title text-ink">{promotion.title}</p>
        <p className="text-ink">{copy.expires(formatDate(promotion.expiresAt))}</p>
        <p className="text-ink-muted">{copy.views(formatNumber(promotion.viewCount))}</p>
        {!promotion.imageUrl && <p className="text-ink-muted">{copy.noImage}</p>}
        <p className="text-ink-muted">{promotionCopy.oneActive}</p>
        {editable && (
          <div className="flex flex-wrap gap-3">
            <Button onClick={onEdit}>{copy.edit}</Button>
            <Button variant="outline" onClick={() => setDeleting(true)}>
              {copy.delete}
            </Button>
          </div>
        )}
      </Card>
      <div className="lg:col-span-2">
        <PromotionPreview
          promotion={{
            title: promotion.title,
            businessName: business.name,
            categoryName: business.categoryName,
            imageUrl: promotion.imageUrl,
            expiresAt: promotion.expiresAt,
          }}
        />
      </div>
      {deleting && (
        <DeletePromotionDialog onClose={() => setDeleting(false)} onDeleted={onDeleted} />
      )}
    </div>
  )
}
