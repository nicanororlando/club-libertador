import { useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router'

import { FEED_PARAMS } from '@/data/paths'
import { useDebouncedValue } from '@/hooks/useDebouncedValue'
import { DISCOVERY_LIMITS } from '@/services/api-types'

export const SEARCH_DELAY_MS = 300

function withParam(params: URLSearchParams, name: string, value: string): URLSearchParams {
  const next = new URLSearchParams(params)
  if (value) next.set(name, value)
  else next.delete(name)
  return next
}

// The feed's filters, kept in the URL (`?q=` and `?categoria=`): the search box writes `q` once
// the member stops typing for 300 ms, and follows the URL when it changes from outside (back).
export function useFeedFilters() {
  const [params, setParams] = useSearchParams()
  const q = (params.get(FEED_PARAMS.query) ?? '').trim().slice(0, DISCOVERY_LIMITS.queryMax)
  const categoryId = params.get(FEED_PARAMS.category) ?? ''
  const [search, setSearch] = useState(q)
  const debounced = useDebouncedValue(search.trim(), SEARCH_DELAY_MS)
  // The last search the box and the URL agreed on, so neither overwrites the other.
  const synced = useRef(q)

  useEffect(() => {
    if (debounced === synced.current) return
    synced.current = debounced
    setParams((current) => withParam(current, FEED_PARAMS.query, debounced), { replace: true })
  }, [debounced, setParams])

  useEffect(() => {
    if (q === synced.current) return
    synced.current = q
    setSearch(q)
  }, [q])

  const setCategory = (id: string) =>
    setParams((current) => withParam(current, FEED_PARAMS.category, id), { replace: true })
  const clear = () => setParams(new URLSearchParams(), { replace: true })

  return { search, setSearch, q, categoryId, setCategory, clear }
}
