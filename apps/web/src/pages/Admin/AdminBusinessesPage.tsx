import { useCallback, useState } from 'react'

import { BusinessDrawer } from '@/components/sections/admin/businesses/BusinessDrawer'
import { BusinessesFilters } from '@/components/sections/admin/businesses/BusinessesFilters'
import { BusinessesTable } from '@/components/sections/admin/businesses/BusinessesTable'
import { Heading } from '@/components/ui/Heading'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { useDebouncedValue } from '@/hooks/useDebouncedValue'
import type { AdminBusinessesSort } from '@/services/adminCatalog'
import type { BusinessStatus } from '@/services/api-types'

const copy = adminCatalogCopy.businesses
const searchDelayMs = 300

// /admin/comercios (spec 16): find a business, edit it, suspend or reactivate it.
export default function AdminBusinessesPage() {
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState<BusinessStatus>()
  const [sort, setSort] = useState<AdminBusinessesSort>('-createdAt')
  const [openBusinessId, setOpenBusinessId] = useState<string>()
  const q = useDebouncedValue(search.trim(), searchDelayMs)
  const closeDrawer = useCallback(() => setOpenBusinessId(undefined), [])

  return (
    <>
      <title>{copy.documentTitle}</title>
      <div className="flex flex-col gap-8">
        <Heading level={2} as="h1">
          {copy.title}
        </Heading>
        <BusinessesFilters
          search={search}
          onSearchChange={setSearch}
          status={status}
          onStatusChange={setStatus}
        />
        <BusinessesTable
          filters={{ q, status, sort }}
          onSortChange={setSort}
          onOpenBusiness={setOpenBusinessId}
        />
      </div>
      <BusinessDrawer businessId={openBusinessId} onClose={closeDrawer} />
    </>
  )
}
