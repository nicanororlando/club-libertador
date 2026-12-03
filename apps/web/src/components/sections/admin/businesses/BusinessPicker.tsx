import { useMemo, useState } from 'react'

import { SelectField, type SelectOption } from '@/components/ui/SelectField'
import { TextField } from '@/components/ui/TextField'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { useDebouncedValue } from '@/hooks/useDebouncedValue'
import { cn } from '@/lib/cn'
import { ADMIN_CATALOG_LIMITS, type BusinessStatus } from '@/services/api-types'

import { useBusinessSearch } from './useAdminBusinesses'

const copy = adminCatalogCopy.businessPicker
const searchDelayMs = 300

interface Choice {
  id: string
  name: string
}

interface BusinessPickerProps {
  label: string
  // The chosen business's id; the placeholder option when none.
  value: string | undefined
  onChange: (businessId: string | undefined) => void
  placeholder: string
  // Only businesses with this status (for example ACTIVE to publish a promotion).
  status?: BusinessStatus
  error?: string
  required?: boolean
  name?: string
  className?: string
}

function pickerHint(search: ReturnType<typeof useBusinessSearch>): string | undefined {
  if (search.isPending) return copy.loading
  return search.isError ? copy.error : undefined
}

// Picks a business by searching its name (GET /admin/businesses?q=): a search box narrows the
// options of a native select, so it works with every keyboard and screen reader.
export function BusinessPicker({
  label,
  value,
  onChange,
  placeholder,
  status,
  error,
  required,
  name,
  className,
}: BusinessPickerProps) {
  const [query, setQuery] = useState('')
  const [chosen, setChosen] = useState<Choice>()
  const q = useDebouncedValue(query.trim(), searchDelayMs)
  const search = useBusinessSearch(q, status)

  const options = useMemo<SelectOption[]>(() => {
    const found = (search.data?.items ?? []).map((business) => ({
      value: business.id,
      label: business.name,
    }))
    const keepChosen = chosen && chosen.id === value && !found.some((o) => o.value === chosen.id)
    return [
      { value: '', label: placeholder },
      ...(keepChosen ? [{ value: chosen.id, label: chosen.name }] : []),
      ...found,
    ]
  }, [search.data, chosen, value, placeholder])

  return (
    <div className={cn('grid gap-4 sm:grid-cols-2', className)}>
      <TextField
        label={copy.search}
        type="search"
        hint={copy.searchHint}
        value={query}
        maxLength={ADMIN_CATALOG_LIMITS.queryMax}
        autoComplete="off"
        spellCheck={false}
        onChange={(event) => setQuery(event.target.value)}
      />
      <SelectField
        label={label}
        name={name}
        options={options}
        value={value ?? ''}
        hint={pickerHint(search)}
        error={error}
        required={required}
        onChange={(event) => {
          const id = event.target.value
          const option = options.find((candidate) => candidate.value === id)
          setChosen(id && option ? { id, name: option.label } : undefined)
          onChange(id || undefined)
        }}
      />
    </div>
  )
}
