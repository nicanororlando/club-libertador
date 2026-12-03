import { describe, expect, it } from 'vitest'

import { mockCategories } from '@/mocks/data'

import { moveUpdates, nextSortOrder } from './categoryOrder'

describe('moveUpdates', () => {
  it('swaps the order with the neighbor', () => {
    expect(moveUpdates(mockCategories, 1, 'up')).toEqual([
      { categoryId: 'cat_02', body: { name: 'Restaurantes', sortOrder: 10 } },
      { categoryId: 'cat_01', body: { name: 'Supermercados', sortOrder: 20 } },
    ])
  })

  it('moves past a neighbor with the same order with one update', () => {
    const tied = [
      { id: 'a', name: 'A', sortOrder: 10 },
      { id: 'b', name: 'B', sortOrder: 10 },
    ]

    expect(moveUpdates(tied, 1, 'up')).toEqual([
      { categoryId: 'b', body: { name: 'B', sortOrder: 9 } },
    ])
    expect(moveUpdates(tied, 0, 'down')).toEqual([
      { categoryId: 'a', body: { name: 'A', sortOrder: 11 } },
    ])
  })

  it('does nothing at the ends', () => {
    expect(moveUpdates(mockCategories, 0, 'up')).toEqual([])
    expect(moveUpdates(mockCategories, mockCategories.length - 1, 'down')).toEqual([])
  })
})

describe('nextSortOrder', () => {
  it('puts a new category after the last one, within the limit', () => {
    expect(nextSortOrder(mockCategories)).toBe(50)
    expect(nextSortOrder([])).toBe(10)
    expect(nextSortOrder([{ id: 'a', name: 'A', sortOrder: 995 }])).toBe(999)
  })
})
