import { CATEGORY_LIMITS, type CategoryRequest, type CategoryResponse } from '@/services/api-types'

export type MoveDirection = 'up' | 'down'

export interface CategoryUpdate {
  categoryId: string
  body: CategoryRequest
}

const sortOrderStep = 10

function clampSortOrder(value: number): number {
  return Math.min(CATEGORY_LIMITS.sortOrderMax, Math.max(CATEGORY_LIMITS.sortOrderMin, value))
}

function update(category: CategoryResponse, sortOrder: number): CategoryUpdate {
  return { categoryId: category.id, body: { name: category.name, sortOrder } }
}

// The updates that move a category one place: it swaps its order with its neighbor, or, when both
// share an order (the API then sorts by id), steps just past it.
export function moveUpdates(
  categories: readonly CategoryResponse[],
  index: number,
  direction: MoveDirection,
): CategoryUpdate[] {
  const offset = direction === 'up' ? -1 : 1
  const category = categories[index]
  const neighbor = categories[index + offset]
  if (!category || !neighbor) return []
  if (category.sortOrder === neighbor.sortOrder) {
    return [update(category, clampSortOrder(neighbor.sortOrder + offset))]
  }
  return [update(category, neighbor.sortOrder), update(neighbor, category.sortOrder)]
}

// The suggested order of a new category: after the last one.
export function nextSortOrder(categories: readonly CategoryResponse[]): number {
  const last = categories.at(-1)?.sortOrder ?? 0
  return clampSortOrder(last + sortOrderStep)
}
