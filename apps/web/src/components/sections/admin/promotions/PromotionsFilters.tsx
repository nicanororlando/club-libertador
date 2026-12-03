import { SelectField, type SelectOption } from '@/components/ui/SelectField'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import type { PromotionStatus } from '@/services/api-types'

import type { PromotionListFilters } from '../adminKeys'
import { BusinessPicker } from '../businesses/BusinessPicker'

const copy = adminCatalogCopy.promotions
const statuses: readonly PromotionStatus[] = ['ACTIVE', 'ENDED', 'DELETED']

const statusOptions: readonly SelectOption[] = [
  { value: '', label: copy.allStatuses },
  ...statuses.map((status) => ({
    value: status,
    label: adminCatalogCopy.promotionStatuses[status],
  })),
]

function isStatus(value: string): value is PromotionStatus {
  return (statuses as readonly string[]).includes(value)
}

interface PromotionsFiltersProps {
  filters: PromotionListFilters
  onChange: (filters: PromotionListFilters) => void
}

export function PromotionsFilters({ filters, onChange }: PromotionsFiltersProps) {
  return (
    <search className="grid gap-4 md:grid-cols-3">
      <BusinessPicker
        label={copy.businessFilter}
        placeholder={copy.allBusinesses}
        value={filters.businessId}
        onChange={(businessId) => onChange({ ...filters, businessId })}
        className="md:col-span-2"
      />
      <SelectField
        label={copy.statusLabel}
        options={statusOptions}
        value={filters.status ?? ''}
        onChange={(event) => {
          const { value } = event.target
          onChange({ ...filters, status: isStatus(value) ? value : undefined })
        }}
      />
    </search>
  )
}
