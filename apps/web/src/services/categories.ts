import type { CategoryRequest, CategoryResponse } from './api-types'
import { apiRequest } from './http'

// Business categories (spec 12): members list them; admins (with MFA) manage them.
const base = '/api/v1/categories'
const adminBase = '/api/v1/admin/categories'

// The member-facing list's query key (catalog pages, specs 13 and 15); admin changes refresh it.
export const categoryKeys = {
  all: ['catalog', 'categories'] as const,
}

function categoryPath(categoryId: string): string {
  return `${adminBase}/${encodeURIComponent(categoryId)}`
}

interface ListOptions {
  // The API lets the browser cache the list for five minutes; admins revalidate it instead.
  fresh?: boolean
}

export async function listCategories(
  signal?: AbortSignal,
  { fresh = false }: ListOptions = {},
): Promise<CategoryResponse[]> {
  const { content } = await apiRequest<CategoryResponse[] | null>(base, {
    signal,
    cache: fresh ? 'no-cache' : undefined,
  })
  return content ?? []
}

export async function createCategory(body: CategoryRequest): Promise<CategoryResponse> {
  const { content } = await apiRequest<CategoryResponse>(adminBase, { method: 'POST', body })
  return content
}

export async function updateCategory(
  categoryId: string,
  body: CategoryRequest,
): Promise<CategoryResponse> {
  const { content } = await apiRequest<CategoryResponse>(categoryPath(categoryId), {
    method: 'PUT',
    body,
  })
  return content
}

export async function deleteCategory(categoryId: string): Promise<void> {
  await apiRequest(categoryPath(categoryId), { method: 'DELETE' })
}
