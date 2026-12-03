import { useMemo } from 'react'

import { TextField } from '@/components/ui/TextField'
import { ToggleChip } from '@/components/ui/ToggleChip'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { favoritesFirst } from '@/features/preferences/favoritesFirst'
import { usePreferences } from '@/features/preferences/usePreferences'
import { useCategories } from '@/hooks/useCategories'
import { DISCOVERY_LIMITS } from '@/services/api-types'

const copy = discoveryCopy.feed

interface CategoryChipsProps {
  selected: string
  onSelect: (categoryId: string) => void
}

// One chip per category plus "Todas", the member's favorites first (spec 20); optional, so it
// disappears if the categories fail to load.
function CategoryChips({ selected, onSelect }: CategoryChipsProps) {
  const categories = useCategories()
  const favoriteIds = usePreferences().data?.favoriteCategoryIds
  const ordered = useMemo(
    () => favoritesFirst(categories.data ?? [], favoriteIds ?? []),
    [categories.data, favoriteIds],
  )
  if (!ordered.length) return null
  return (
    <fieldset className="min-w-0">
      <legend className="mb-2 font-medium text-ink">{copy.categories}</legend>
      <div className="-mx-6 flex gap-2 overflow-x-auto px-6 pb-2 lg:mx-0 lg:flex-wrap lg:px-0">
        <ToggleChip label={copy.allCategories} pressed={!selected} onClick={() => onSelect('')} />
        {ordered.map((category) => (
          <ToggleChip
            key={category.id}
            label={category.name}
            pressed={selected === category.id}
            onClick={() => onSelect(category.id)}
          />
        ))}
      </div>
    </fieldset>
  )
}

interface FeedFiltersProps {
  search: string
  onSearchChange: (value: string) => void
  categoryId: string
  onCategoryChange: (categoryId: string) => void
}

export function FeedFilters({
  search,
  onSearchChange,
  categoryId,
  onCategoryChange,
}: FeedFiltersProps) {
  return (
    <search className="flex flex-col gap-6">
      <TextField
        label={copy.searchLabel}
        hint={copy.searchHint}
        type="search"
        value={search}
        onChange={(event) => onSearchChange(event.target.value)}
        maxLength={DISCOVERY_LIMITS.queryMax}
        autoComplete="off"
        enterKeyHint="search"
        className="max-w-xl"
      />
      <CategoryChips selected={categoryId} onSelect={onCategoryChange} />
    </search>
  )
}
