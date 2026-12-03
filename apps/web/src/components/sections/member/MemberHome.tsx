import { lazy, Suspense, useId } from 'react'
import { ErrorBoundary } from 'react-error-boundary'

import { PageLoading } from '@/components/layout/PageLoading'
import { CredentialShortcut } from '@/components/sections/credential/CredentialShortcut'
import { PromotionFeed } from '@/components/sections/discovery/PromotionFeed'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { sessionCopy } from '@/data/es-AR/session'
import { paths } from '@/data/paths'
import { canShowCredential, resolveAccess, type Viewer } from '@/features/session/access'
import { useViewer } from '@/features/session/useViewer'
import type { MeResponse } from '@/services/api-types'
import { reportError } from '@/services/telemetry'

import { loadMemberWelcome } from './loadMemberWelcome'
import { MemberWelcomeCard } from './MemberWelcomeCard'
import { useWelcomeCardDismissal } from './useWelcomeCardDismissal'

const copy = sessionCopy.memberHome

const MemberWelcome = lazy(loadMemberWelcome)

// What the welcome falls back to if its chunk fails: the greeting and the way in.
function MembershipStatus({ me }: { me: MeResponse }) {
  return (
    <Section>
      <div className="flex flex-col items-start gap-6">
        <Heading level={2} as="h1">
          {copy.greeting(me.displayName)}
        </Heading>
        <p className="text-lead text-ink-muted">
          {me.emailVerified ? copy.inactive : copy.unverified}
        </p>
        <ButtonLink to={me.emailVerified ? paths.plans : paths.verifyEmail}>
          {me.emailVerified ? copy.seePlans : copy.verify}
        </ButtonLink>
      </div>
    </Section>
  )
}

function Welcome({ me }: { me: MeResponse }) {
  return (
    <ErrorBoundary
      fallback={<MembershipStatus me={me} />}
      onError={(error) => reportError(error, { boundary: 'member-welcome' })}
    >
      <Suspense fallback={<PageLoading />}>
        <MemberWelcome me={me} />
      </Suspense>
    </ErrorBoundary>
  )
}

function Feed({ me }: { me: MeResponse }) {
  const headingId = useId()
  const card = useWelcomeCardDismissal(me.id)
  const entitled = canShowCredential(me)
  const dismissCard = () => {
    card.dismiss()
    // The card and its focused button go away: the focus moves to the page's heading.
    document.getElementById(headingId)?.focus()
  }
  return (
    <Section>
      <div className="flex flex-col gap-10">
        <Heading level={2} as="h1" id={headingId} tabIndex={-1} className="outline-none">
          {copy.greeting(me.displayName)}
        </Heading>
        {entitled && !card.dismissed && <MemberWelcomeCard onDismiss={dismissCard} />}
        {entitled && card.dismissed && <CredentialShortcut />}
        <PromotionFeed />
      </div>
    </Section>
  )
}

function MemberHomeContent({ viewer }: { viewer: Viewer }) {
  if (viewer.kind === 'error') {
    return (
      <Section>
        <p role="alert" className="text-error">
          {copy.error}
        </p>
      </Section>
    )
  }
  if (viewer.kind !== 'member') return <PageLoading />
  // The same rule as the `subscriber` routes: a verified member with access, or an admin.
  if (resolveAccess('subscriber', viewer).type === 'allow') {
    return <Feed key={viewer.me.id} me={viewer.me} />
  }
  return <Welcome me={viewer.me} />
}

// The member home: the promotion feed for members with access (spec 15), with the "¡Ya sos
// socio!" card until the member closes it; otherwise the welcome, how the club works and the way
// in (the plans, or verifying the email first).
export function MemberHome() {
  const viewer = useViewer()
  return (
    <>
      <title>{copy.documentTitle}</title>
      <MemberHomeContent viewer={viewer} />
    </>
  )
}
