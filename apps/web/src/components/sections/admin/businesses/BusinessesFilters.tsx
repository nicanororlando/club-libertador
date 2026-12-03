import { SelectField, type SelectOption } from '@/components/ui/SelectField'
import { TextField } from '@/components/ui/TextField'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { ADMIN_CATALOG_LIMITS, type BusinessStatus } from '@/services/api-types'

const copy = adminCatalogCopy.businesses
const statuses: readonly BusinessStatus[] = ['ACTIVE', 'SUSPENDED']

const statusOptions: readonly SelectOption[] = [
  { value: '', label: copy.allStatuses },
  ...statuses.map((status) => ({
    value: status,
    label: adminCatalogCopy.businessStatuses[status],
  })),
]

function isStatus(value: string): value is BusinessStatus {
  return (statuses as readonly string[]).includes(value)
}

interface BusinessesFiltersProps {
  search: string
  onSearchChange: (value: string) => void
  status: BusinessStatus | undefined
  onStatusChange: (value: BusinessStatus | undefined) => void
}

export function BusinessesFilters({
  search,
  onSearchChange,
  status,
  onStatusChange,
}: BusinessesFiltersProps) {
  return (
    <search className="grid gap-4 md:grid-cols-3">
      <TextField
        label={copy.searchLabel}
        className="md:col-span-2"
        hint={copy.searchHint}
        type="search"
        value={search}
        onChange={(event) => onSearchChange(event.target.value)}
        maxLength={ADMIN_CATALOG_LIMITS.queryMax}
        autoComplete="off"
        spellCheck={false}
      />
      <SelectField
        label={copy.statusLabel}
        options={statusOptions}
        value={status ?? ''}
        onChange={(event) => {
          const { value } = event.target
          onStatusChange(isStatus(value) ? value : undefined)
        }}
      />
    </search>
  )
}
