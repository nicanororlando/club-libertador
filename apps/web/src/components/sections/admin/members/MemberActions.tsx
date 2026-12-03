import { useRef } from 'react'

import { Button } from '@/components/ui/Button'
import { ConfirmDialog } from '@/components/ui/ConfirmDialog'
import { adminCopy } from '@/data/es-AR/admin'
import { openDialog } from '@/lib/dialog'
import { formatDate } from '@/lib/format'
import type { AdminMemberDetail } from '@/services/api-types'

import { ComplimentaryDialog } from './ComplimentaryDialog'
import { DetailGroup } from './MemberDetails'
import { adminErrorMessage, planLabel } from './memberLabels'
import { useEndComplimentary, useSetAdminRole } from './useAdminMembers'

const copy = adminCopy.drawer

interface MemberActionProps {
  member: AdminMemberDetail
  // Announces what changed (for example "La cortesía terminó.").
  onDone: (message: string) => void
}

export function ComplimentaryActions({ member, onDone }: MemberActionProps) {
  const grantRef = useRef<HTMLDialogElement>(null)
  const endRef = useRef<HTMLDialogElement>(null)
  const end = useEndComplimentary(member.id)
  const { complimentary } = member
  const endCopy = adminCopy.endDialog

  return (
    <DetailGroup title={copy.complimentary}>
      <p className="text-ink-muted">
        {complimentary
          ? copy.complimentaryUntil(planLabel(complimentary.plan), formatDate(complimentary.until))
          : copy.noComplimentary}
      </p>
      <div className="flex flex-wrap gap-3">
        <Button variant="outline" onClick={() => openDialog(grantRef.current)}>
          {complimentary ? copy.extend : copy.grant}
        </Button>
        {complimentary && (
          <Button variant="ghost" onClick={() => openDialog(endRef.current)}>
            {copy.end}
          </Button>
        )}
      </div>
      <ComplimentaryDialog
        dialogRef={grantRef}
        member={member}
        onGranted={() => onDone(adminCopy.grantDialog.done)}
      />
      <ConfirmDialog
        dialogRef={endRef}
        title={endCopy.title(member.displayName)}
        description={endCopy.description}
        confirmLabel={endCopy.confirm}
        pendingLabel={endCopy.pending}
        cancelLabel={endCopy.cancel}
        pending={end.isPending}
        error={end.isError ? adminErrorMessage(end.error) : undefined}
        onClose={end.reset}
        onConfirm={() =>
          end.mutate(undefined, {
            onSuccess: () => {
              endRef.current?.close()
              onDone(endCopy.done)
            },
          })
        }
      />
    </DetailGroup>
  )
}

export function AdminRoleAction({ member, onDone }: MemberActionProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const setRole = useSetAdminRole(member.id)
  const dialogCopy = member.isAdmin ? adminCopy.revokeAdminDialog : adminCopy.grantAdminDialog

  return (
    <DetailGroup title={copy.role}>
      <p className="text-ink-muted">{member.isAdmin ? copy.isAdmin : copy.isNotAdmin}</p>
      <div>
        <Button variant="outline" onClick={() => openDialog(dialogRef.current)}>
          {member.isAdmin ? copy.removeAdmin : copy.makeAdmin}
        </Button>
      </div>
      <ConfirmDialog
        dialogRef={dialogRef}
        title={dialogCopy.title(member.displayName)}
        description={dialogCopy.description}
        confirmLabel={dialogCopy.confirm}
        pendingLabel={dialogCopy.pending}
        cancelLabel={dialogCopy.cancel}
        pending={setRole.isPending}
        error={setRole.isError ? adminErrorMessage(setRole.error) : undefined}
        onClose={setRole.reset}
        onConfirm={() =>
          setRole.mutate(!member.isAdmin, {
            onSuccess: () => {
              dialogRef.current?.close()
              onDone(dialogCopy.done)
            },
          })
        }
      />
    </DetailGroup>
  )
}
