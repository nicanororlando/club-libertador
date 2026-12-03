import { TextField } from '@/components/ui/TextField'
import { insightsCopy } from '@/data/es-AR/insights'
import type { AdminRedemptionsFilters } from '@/services/adminRedemptions'

import { BusinessPicker } from '../businesses/BusinessPicker'

const copy = insightsCopy.admin

interface RedemptionsFiltersProps {
  filters: AdminRedemptionsFilters
  rangeInvalid: boolean
  onChange: (filters: AdminRedemptionsFilters) => void
}

// The report's filters: two club days (inclusive) and a business.
export function RedemptionsFilters({ filters, rangeInvalid, onChange }: RedemptionsFiltersProps) {
  const error = rangeInvalid ? copy.rangeInvalid : undefined
  return (
    <search className="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
      <TextField
        label={copy.from}
        name="from"
        type="date"
        value={filters.from}
        max={filters.to || undefined}
        required
        aria-invalid={rangeInvalid || undefined}
        onChange={(event) => onChange({ ...filters, from: event.target.value })}
      />
      <TextField
        label={copy.to}
        name="to"
        type="date"
        value={filters.to}
        min={filters.from || undefined}
        required
        error={error}
        onChange={(event) => onChange({ ...filters, to: event.target.value })}
      />
      <BusinessPicker
        label={copy.businessFilter}
        placeholder={copy.allBusinesses}
        value={filters.businessId}
        onChange={(businessId) => onChange({ ...filters, businessId })}
        className="md:col-span-2"
      />
    </search>
  )
}
