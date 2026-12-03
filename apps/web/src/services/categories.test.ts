import { afterEach, describe, expect, it, vi } from 'vitest'

import { mockCategories } from '@/mocks/data'

import { createCategory, deleteCategory, listCategories, updateCategory } from './categories'
import { setAccessTokenProvider } from './http'

// The requests the service sent (the handlers in src/mocks answer them).
function spyOnRequests() {
  const fetchSpy = vi.spyOn(globalThis, 'fetch')
  return () =>
    fetchSpy.mock.calls.map(([path, init]) => ({
      method: init?.method,
      path,
      cache: init?.cache,
      authorization: new Headers(init?.headers).get('Authorization'),
      body: typeof init?.body === 'string' ? (JSON.parse(init.body) as unknown) : undefined,
    }))
}

describe('categories service', () => {
  let removeProvider: (() => void) | undefined
  afterEach(() => removeProvider?.())

  it('lists the categories with the member token, from the browser cache unless fresh', async () => {
    removeProvider = setAccessTokenProvider(() => Promise.resolve('token-1'))
    const requests = spyOnRequests()

    expect(await listCategories()).toEqual(mockCategories)
    await listCategories(undefined, { fresh: true })

    expect(requests().map(({ cache, authorization }) => ({ cache, authorization }))).toEqual([
      { cache: undefined, authorization: 'Bearer token-1' },
      { cache: 'no-cache', authorization: 'Bearer token-1' },
    ])
  })

  it('creates, updates and deletes through the admin routes', async () => {
    removeProvider = setAccessTokenProvider(() => Promise.resolve('token-1'))
    const requests = spyOnRequests()
    const body = { name: 'Mascotas', sortOrder: 110 }

    expect(await createCategory(body)).toEqual({ id: 'cat_new', ...body })
    expect(await updateCategory('cat_01', body)).toEqual({ id: 'cat_01', ...body })
    await deleteCategory('cat_01')

    expect(requests().map(({ method, path, body: sent }) => ({ method, path, sent }))).toEqual([
      { method: 'POST', path: '/api/v1/admin/categories', sent: body },
      { method: 'PUT', path: '/api/v1/admin/categories/cat_01', sent: body },
      { method: 'DELETE', path: '/api/v1/admin/categories/cat_01', sent: undefined },
    ])
  })
})
