import { useId } from 'react'

import {
  PromotionCard,
  type PromotionCardContent,
} from '@/components/sections/discovery/PromotionCard'
import { Heading } from '@/components/ui/Heading'
import { promotionCopy } from '@/data/es-AR/promotion'

// The member's card for the promotion as it's being written (spec 14: preview of the member card).
export function PromotionPreview({ promotion }: { promotion: PromotionCardContent }) {
  const headingId = useId()
  return (
    <section aria-labelledby={headingId} className="flex flex-col gap-4">
      <Heading level={4} as="h2" id={headingId}>
        {promotionCopy.form.preview}
      </Heading>
      <PromotionCard promotion={promotion} imageLoading="eager" />
    </section>
  )
}
