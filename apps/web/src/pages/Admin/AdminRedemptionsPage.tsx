import { Download } from 'lucide-react'
import { useState } from 'react'

import {
  defaultRedemptionFilters,
  exportErrorMessage,
  isValidRange,
  useExportRedemptions,
} from '@/components/sections/admin/redemptions/useAdminRedemptions'
import { RedemptionsFilters } from '@/components/sections/admin/redemptions/RedemptionsFilters'
import { RedemptionsTable } from '@/components/sections/admin/redemptions/RedemptionsTable'
import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { insightsCopy } from '@/data/es-AR/insights'
import { clock } from '@/lib/clock'
import { cn } from '@/lib/cn'
import type { AdminRedemptionsFilters } from '@/services/adminRedemptions'

const copy = insightsCopy.admin

// /admin/canjes (spec 19): every redemption by club day and business, with the CSV download.
export default function AdminRedemptionsPage() {
  const [filters, setFilters] = useState<AdminRedemptionsFilters>(() =>
    defaultRedemptionFilters(clock.now()),
  )
  const download = useExportRedemptions()
  const valid = isValidRange(filters)

  return (
    <>
      <title>{copy.documentTitle}</title>
      <div className="flex flex-col gap-8">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <div className="flex flex-col gap-3">
            <Heading level={2} as="h1">
              {copy.title}
            </Heading>
            <p className="text-ink-muted">{copy.description}</p>
          </div>
          <Button
            variant="outline"
            disabled={!valid || download.isPending}
            onClick={() => download.mutate(filters)}
          >
            <Download aria-hidden="true" className="size-5" />
            {download.isPending ? copy.downloading : copy.download}
          </Button>
        </div>
        {/* Stays mounted (as sr-only while empty) so the message is announced. */}
        <output className={cn('block text-primary', !download.isSuccess && 'sr-only')}>
          {download.isSuccess ? copy.downloaded : ''}
        </output>
        {download.isError && (
          <p role="alert" className="text-error">
            {exportErrorMessage(download.error)}
          </p>
        )}
        <RedemptionsFilters
          filters={filters}
          rangeInvalid={!valid}
          onChange={(next) => {
            download.reset()
            setFilters(next)
          }}
        />
        <RedemptionsTable filters={filters} enabled={valid} />
      </div>
    </>
  )
}
