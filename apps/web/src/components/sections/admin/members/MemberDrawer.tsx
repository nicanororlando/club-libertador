import { useEffect, useRef, useState } from 'react'

import { PageLoading } from '@/components/layout/PageLoading'
import { Drawer } from '@/components/ui/Drawer'
import { LoadError } from '@/components/ui/LoadError'
import { adminCopy } from '@/data/es-AR/admin'
import { cn } from '@/lib/cn'
import { openDialog } from '@/lib/dialog'
import { ApiError } from '@/services/http'

import { AdminRoleAction, ComplimentaryActions } from './MemberActions'
import { MemberDetails } from './MemberDetails'

import { useAdminMember } from './useAdminMembers'

const copy = adminCopy.drawer

interface MemberDrawerProps {
  // The member to show; the drawer opens when it's set.
  memberId: string | undefined
  onClose: () => void
}

function isNotFound(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404
}

function MemberDrawerContent({ memberId }: { memberId: string }) {
  const member = useAdminMember(memberId)
  const [done, setDone] = useState('')

  if (member.isPending) return <PageLoading label={copy.loading} />
  if (member.isError) {
    return (
      <LoadError
        message={isNotFound(member.error) ? adminCopy.errors.member_not_found : copy.error}
        retryLabel={copy.retry}
        onRetry={() => void member.refetch()}
      />
    )
  }
  return (
    <>
      <output className={cn('block text-primary', done && 'mb-6')}>{done}</output>
      <div className="flex flex-col gap-8">
        <MemberDetails member={member.data} />
        <ComplimentaryActions member={member.data} onDone={setDone} />
        <AdminRoleAction member={member.data} onDone={setDone} />
      </div>
    </>
  )
}

// The member's detail and actions, in a drawer over the list.
export function MemberDrawer({ memberId, onClose }: MemberDrawerProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const member = useAdminMember(memberId)

  useEffect(() => {
    if (memberId !== undefined && !dialogRef.current?.open) openDialog(dialogRef.current)
  }, [memberId])

  return (
    <Drawer
      dialogRef={dialogRef}
      title={member.data?.displayName ?? copy.loading}
      closeLabel={copy.close}
      onClose={onClose}
    >
      {memberId !== undefined && <MemberDrawerContent key={memberId} memberId={memberId} />}
    </Drawer>
  )
}
