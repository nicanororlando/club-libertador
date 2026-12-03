import { useMemo } from 'react'

import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { landing } from '@/data/es-AR/landing'
import { sessionCopy } from '@/data/es-AR/session'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { paths } from '@/data/paths'
import { useCategories } from '@/hooks/useCategories'
import type { MeResponse } from '@/services/api-types'

import { CredentialIllustration } from './CredentialIllustration'
import { ConfirmationIllustration, FeedIllustration, PlanIllustration } from './TourIllustrations'
import { WelcomeFaq } from './WelcomeFaq'
import { WelcomeTour, type TourStep } from './WelcomeTour'

const copy = welcomeCopy
const tour = copy.tour

// The real category names for the feed example; the landing's default ones if they can't load.
function useCategoryNames(): readonly string[] | null {
  const categories = useCategories()
  if (categories.isPending) return null
  const names = categories.data?.map((category) => category.name) ?? []
  return names.length ? names : landing.categories.items
}

function useTourSteps(me: MeResponse): TourStep[] {
  const categoryNames = useCategoryNames()
  return useMemo(
    () => [
      {
        id: 'plan',
        title: tour.plan.title,
        description: tour.plan.description(me.trialAvailable),
        illustration: () => <PlanIllustration trialAvailable={me.trialAvailable} />,
      },
      {
        id: 'promociones',
        title: tour.discover.title,
        description: tour.discover.description,
        illustration: () => <FeedIllustration categoryNames={categoryNames} />,
      },
      {
        id: 'credencial',
        title: tour.credential.title,
        description: tour.credential.description,
        illustration: (live) => <CredentialIllustration live={live} />,
      },
      {
        id: 'canje',
        title: tour.confirmation.title,
        description: tour.confirmation.description,
        illustration: () => <ConfirmationIllustration memberName={me.displayName} />,
      },
    ],
    [me.trialAvailable, me.displayName, categoryNames],
  )
}

function PrimaryAction({ me }: { me: MeResponse }) {
  if (!me.emailVerified) {
    return (
      <>
        <p className="text-ink-muted">{sessionCopy.memberHome.unverified}</p>
        <ButtonLink to={paths.verifyEmail}>{sessionCopy.memberHome.verify}</ButtonLink>
      </>
    )
  }
  return (
    <ButtonLink to={paths.plans}>{me.trialAvailable ? copy.startTrial : copy.seePlans}</ButtonLink>
  )
}

// The home of a signed-in member without access: a personal welcome, what the club is, the
// walkthrough of how it works and the way in (the plans, or verifying the email first).
export default function MemberWelcome({ me }: { me: MeResponse }) {
  const steps = useTourSteps(me)
  return (
    <Section>
      <div className="flex flex-col gap-16">
        <div className="flex max-w-3xl flex-col items-start gap-6">
          <Heading level={2} as="h1">
            {copy.hello(me.displayName)} <span className="block">{copy.title}</span>
          </Heading>
          <p className="text-lead text-ink-muted">{copy.lead}</p>
          <PrimaryAction me={me} />
        </div>
        <WelcomeTour steps={steps} />
        <WelcomeFaq />
      </div>
    </Section>
  )
}
