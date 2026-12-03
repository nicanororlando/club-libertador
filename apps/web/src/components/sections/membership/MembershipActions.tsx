import { useCallback, useState } from 'react'

import { Button } from '@/components/ui/Button'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { membershipCopy } from '@/data/es-AR/membership'
import { paths } from '@/data/paths'
import type { MeSubscription } from '@/services/api-types'

import { billingErrorMessage } from './billingErrors'
import { CancelSubscriptionDialog } from './CancelSubscriptionDialog'
import { isLive } from './membershipState'
import { PauseDialog } from './PauseDialog'
import type { MembershipChange } from './useMembershipChange'
import { useResumeSubscription } from './useSubscription'

const copy = membershipCopy.actions

interface MembershipActionsProps {
  subscription: MeSubscription | null
  onChanged: (change: MembershipChange) => void
}

// What the member can do with the subscription in its current status.
export function MembershipActions({ subscription, onChanged }: MembershipActionsProps) {
  const [dialog, setDialog] = useState<'pause' | 'cancel'>()
  const resume = useResumeSubscription()
  const closeDialog = useCallback(() => setDialog(undefined), [])
  const status = subscription?.status
  const live = isLive(subscription)

  return (
    <Card className="flex flex-col gap-4">
      <Heading level={4} as="h2">
        {copy.title}
      </Heading>
      <div className="flex flex-wrap gap-3">
        <ButtonLink to={paths.plans} variant={live ? 'outline' : 'primary'}>
          {live ? copy.changePlan : copy.choosePlan}
        </ButtonLink>
        {status === 'ACTIVE' && (
          <Button variant="outline" onClick={() => setDialog('pause')}>
            {copy.pause}
          </Button>
        )}
        {status === 'PAUSED' && (
          <Button
            disabled={resume.isPending}
            onClick={() =>
              resume.mutate(undefined, {
                onSuccess: (updated) => onChanged({ reason: 'resume', subscription: updated }),
              })
            }
          >
            {resume.isPending ? copy.resuming : copy.resume}
          </Button>
        )}
        {live && (
          <Button variant="outline" onClick={() => setDialog('cancel')}>
            {copy.cancel}
          </Button>
        )}
      </div>
      {resume.isError && (
        <p role="alert" className="text-error">
          {billingErrorMessage(resume.error)}
        </p>
      )}
      {dialog === 'pause' && (
        <PauseDialog
          onClose={closeDialog}
          onPaused={(updated) => onChanged({ reason: 'pause', subscription: updated })}
        />
      )}
      {dialog === 'cancel' && (
        <CancelSubscriptionDialog
          onClose={closeDialog}
          onCancelled={(updated) => onChanged({ reason: 'cancel', subscription: updated })}
        />
      )}
    </Card>
  )
}
