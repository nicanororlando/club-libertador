import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import type { CategoryRequest } from '@/services/api-types'
import {
  categoryKeys,
  createCategory,
  deleteCategory,
  listCategories,
  updateCategory,
} from '@/services/categories'

import { adminKeys } from '../adminKeys'
import type { CategoryUpdate } from './categoryOrder'

// The admin list revalidates the browser-cached GET /api/v1/categories, so it shows every change.
export function useAdminCategories() {
  return useQuery({
    queryKey: adminKeys.categories,
    queryFn: ({ signal }) => listCategories(signal, { fresh: true }),
  })
}

// Every change, applied or not, refreshes the admin list and the members' list.
function useRefreshCategories() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: adminKeys.categories }),
      queryClient.invalidateQueries({ queryKey: categoryKeys.all }),
    ])
}

// Creates a category, or updates it when `categoryId` is set.
export function useSaveCategory(categoryId: string | undefined) {
  const refresh = useRefreshCategories()
  return useMutation({
    mutationFn: (body: CategoryRequest) =>
      categoryId ? updateCategory(categoryId, body) : createCategory(body),
    onSettled: refresh,
  })
}

export function useDeleteCategory(categoryId: string) {
  const refresh = useRefreshCategories()
  return useMutation({
    mutationFn: () => deleteCategory(categoryId),
    onSettled: refresh,
  })
}

// Applies the updates of a move in order (a swap is two updates).
export function useMoveCategory() {
  const refresh = useRefreshCategories()
  return useMutation({
    mutationFn: async (updates: readonly CategoryUpdate[]) => {
      for (const { categoryId, body } of updates) {
        await updateCategory(categoryId, body)
      }
    },
    onSettled: refresh,
  })
}
