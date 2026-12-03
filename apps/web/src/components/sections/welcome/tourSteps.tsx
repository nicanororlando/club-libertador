import { CredentialIllustration } from './CredentialIllustration'
import { ConfirmationIllustration, FeedIllustration, PlanIllustration } from './TourIllustrations'
import type { TourStep } from './WelcomeTour'
import { welcomeCopy } from '@/data/es-AR/welcome'

const tour = welcomeCopy.tour

interface TourStepOptions {
  // Whether the plans step offers the free month (members who haven't used it, and visitors).
  trialAvailable: boolean
  // The categories of the feed example; null while they load.
  categoryNames: readonly string[] | null
  // Who appears on the counter's green screen.
  memberName: string
}

// The four steps of "Cómo funciona", shared by the landing (example data) and the welcome of a
// member without access (their name and the real categories).
export function tourSteps({
  trialAvailable,
  categoryNames,
  memberName,
}: TourStepOptions): TourStep[] {
  return [
    {
      id: 'plan',
      title: tour.plan.title,
      description: tour.plan.description(trialAvailable),
      illustration: () => <PlanIllustration trialAvailable={trialAvailable} />,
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
      illustration: () => <ConfirmationIllustration memberName={memberName} />,
    },
  ]
}
