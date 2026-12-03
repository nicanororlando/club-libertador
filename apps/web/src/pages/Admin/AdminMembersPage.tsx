import { useCallback, useState } from 'react'

import { MembersFilters } from '@/components/sections/admin/members/MembersFilters'
import { MembersTable } from '@/components/sections/admin/members/MembersTable'
import { MemberDrawer } from '@/components/sections/admin/members/MemberDrawer'
import { Heading } from '@/components/ui/Heading'
import { adminCopy } from '@/data/es-AR/admin'
import { useDebouncedValue } from '@/hooks/useDebouncedValue'
import type { AdminMembersSort } from '@/services/adminMembers'
import type { AdminMemberStatus } from '@/services/api-types'

const copy = adminCopy.members
const searchDelayMs = 300

export default function AdminMembersPage() {
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState<AdminMemberStatus>()
  const [sort, setSort] = useState<AdminMembersSort>('-createdAt')
  const [openMemberId, setOpenMemberId] = useState<string>()
  const q = useDebouncedValue(search.trim(), searchDelayMs)
  const closeDrawer = useCallback(() => setOpenMemberId(undefined), [])

  return (
    <>
      <title>{copy.documentTitle}</title>
      <div className="flex flex-col gap-8">
        <Heading level={2} as="h1">
          {copy.title}
        </Heading>
        <MembersFilters
          search={search}
          onSearchChange={setSearch}
          status={status}
          onStatusChange={setStatus}
        />
        <MembersTable
          filters={{ q, status, sort }}
          onSortChange={setSort}
          onOpenMember={setOpenMemberId}
        />
      </div>
      <MemberDrawer memberId={openMemberId} onClose={closeDrawer} />
    </>
  )
}
