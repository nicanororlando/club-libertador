// The member's favorite categories first, in the member's order, then the rest in their usual
// order. Unknown or deleted favorites are skipped.
export function favoritesFirst<Category extends { id: string }>(
  categories: readonly Category[],
  favoriteIds: readonly string[],
): Category[] {
  const byId = new Map(categories.map((category) => [category.id, category]))
  const favorites = favoriteIds.flatMap((id) => byId.get(id) ?? [])
  const favoriteSet = new Set(favorites.map((category) => category.id))
  return [...favorites, ...categories.filter((category) => !favoriteSet.has(category.id))]
}
