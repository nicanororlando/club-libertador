import { Navigate, useLocation } from 'react-router'

import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { sessionCopy } from '@/data/es-AR/session'
import { paths } from '@/data/paths'
import { safeReturnTo } from '@/features/session/returnTo'
import { useViewer } from '@/features/session/useViewer'

import { useVerifyEmail } from './useVerifyEmail'

const copy = sessionCopy.verifyEmail

function useReturnPath(): string {
  const state: unknown = useLocation().state
  const from = (state as { from?: unknown } | null)?.from
  return from === undefined ? paths.home : safeReturnTo(from)
}

function statusMessage({ resent, stillUnverified }: { resent: boolean; stillUnverified: boolean }) {
  if (stillUnverified) return copy.stillUnverified
  return resent ? copy.resent : ''
}

export default function VerifyEmailPage() {
  const viewer = useViewer()
  const returnPath = useReturnPath()
  const { resend, resendError, cooldownSeconds, check } = useVerifyEmail()

  if (viewer.kind !== 'member') return null
  if (viewer.me.emailVerified || check.data === true) return <Navigate to={returnPath} replace />

  const coolingDown = cooldownSeconds > 0
  const errorMessage = resendError
    ? copy.errors[resendError]
    : check.isError
      ? copy.errors.refresh
      : undefined

  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <div className="flex max-w-2xl flex-col items-start gap-6">
          <Heading level={2} as="h1">
            {copy.title}
          </Heading>
          <p className="text-lead text-ink-muted">{copy.description(viewer.me.email)}</p>
          <div className="flex flex-wrap gap-3">
            <Button onClick={() => resend.mutate()} disabled={resend.isPending || coolingDown}>
              {coolingDown ? copy.resendIn(cooldownSeconds) : copy.resend}
            </Button>
            <Button variant="outline" onClick={() => check.mutate()} disabled={check.isPending}>
              {check.isPending ? copy.checking : copy.alreadyVerified}
            </Button>
          </div>
          <output className="text-ink-muted">
            {statusMessage({ resent: resend.isSuccess, stillUnverified: check.data === false })}
          </output>
          {errorMessage && (
            <p role="alert" className="text-error">
              {errorMessage}
            </p>
          )}
        </div>
      </Section>
    </>
  )
}
