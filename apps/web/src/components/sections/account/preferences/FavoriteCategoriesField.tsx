import { useId } from 'react'

import { ToggleChip } from '@/components/ui/ToggleChip'
import { accountCopy } from '@/data/es-AR/account'
import { useCategories } from '@/hooks/useCategories'
import { PREFERENCES_LIMITS } from '@/services/api-types'

const copy = accountCopy.preferences.favorites
const max = PREFERENCES_LIMITS.favoritesMax

interface FavoriteCategoriesFieldProps {
  // In the member's order: a newly chosen category goes last.
  selected: readonly string[]
  onChange: (categoryIds: string[]) => void
}

// The member's favorite categories (at most 10), shown first in the feed's filter.
export function FavoriteCategoriesField({ selected, onChange }: FavoriteCategoriesFieldProps) {
  const hintId = useId()
  const categories = useCategories()
  const full = selected.length >= max

  const toggle = (categoryId: string) =>
    onChange(
      selected.includes(categoryId)
        ? selected.filter((id) => id !== categoryId)
        : [...selected, categoryId],
    )

  return (
    <fieldset className="min-w-0" aria-describedby={hintId}>
      <legend className="mb-2 font-medium text-ink">{copy.legend}</legend>
      <p id={hintId} className="mb-3 text-ink-subtle">
        {copy.hint(max)}
      </p>
      {categories.data?.length ? (
        <div className="flex flex-wrap gap-2">
          {categories.data.map((category) => {
            const pressed = selected.includes(category.id)
            return (
              <ToggleChip
                key={category.id}
                label={category.name}
                pressed={pressed}
                disabled={full && !pressed}
                onClick={() => toggle(category.id)}
              />
            )
          })}
        </div>
      ) : (
        !categories.isPending && <p className="text-ink-muted">{copy.none}</p>
      )}
      <output className="mt-2 block text-ink-muted">{full ? copy.limitReached(max) : ''}</output>
    </fieldset>
  )
}
