import { SelectField, type SelectOption } from '@/components/ui/SelectField'
import { TextField } from '@/components/ui/TextField'
import { adminCopy } from '@/data/es-AR/admin'
import { ADMIN_MEMBERS_QUERY_MAX, type AdminMemberStatus } from '@/services/api-types'

const copy = adminCopy.members

const statusFilters: readonly AdminMemberStatus[] = [
  'ACTIVE',
  'PAST_DUE',
  'PAUSED',
  'CANCELLED',
  'COMPLIMENTARY',
  'NONE',
]

const statusOptions: readonly SelectOption[] = [
  { value: '', label: copy.allStatuses },
  ...statusFilters.map((status) => ({ value: status, label: adminCopy.statuses[status] })),
]

function isStatusFilter(value: string): value is AdminMemberStatus {
  return (statusFilters as readonly string[]).includes(value)
}

interface MembersFiltersProps {
  search: string
  onSearchChange: (value: string) => void
  status: AdminMemberStatus | undefined
  onStatusChange: (value: AdminMemberStatus | undefined) => void
}

export function MembersFilters({
  search,
  onSearchChange,
  status,
  onStatusChange,
}: MembersFiltersProps) {
  return (
    <search className="grid gap-4 md:grid-cols-3">
      <TextField
        label={copy.searchLabel}
        className="md:col-span-2"
        hint={copy.searchHint}
        type="search"
        value={search}
        onChange={(event) => onSearchChange(event.target.value)}
        maxLength={ADMIN_MEMBERS_QUERY_MAX}
        autoComplete="off"
        spellCheck={false}
      />
      <SelectField
        label={copy.statusLabel}
        options={statusOptions}
        value={status ?? ''}
        onChange={(event) => {
          const { value } = event.target
          onStatusChange(isStatusFilter(value) ? value : undefined)
        }}
      />
    </search>
  )
}
