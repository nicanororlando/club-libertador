import { useQuery } from '@tanstack/react-query'

import { categoryKeys, listCategories } from '@/services/categories'

// The member-facing category list, shared by the business form, the feed filters and the admin
// catalog pages.
export function useCategories() {
  return useQuery({
    queryKey: categoryKeys.all,
    queryFn: ({ signal }) => listCategories(signal),
  })
}
