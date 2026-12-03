import { useState } from 'react'

import { businessTourSteps } from '@/components/sections/welcome/businessTourSteps'
import { tourSteps } from '@/components/sections/welcome/tourSteps'
import { WelcomeTour } from '@/components/sections/welcome/WelcomeTour'
import { Section } from '@/components/ui/Section'
import { ToggleChip } from '@/components/ui/ToggleChip'
import { landing } from '@/data/es-AR/landing'
import { sectionIds } from '@/data/sectionIds'
import { welcomeCopy } from '@/data/es-AR/welcome'

const audienceCopy = welcomeCopy.tour.audience

// The walkthrough members see before subscribing, with example data only: the default categories
// and an example member, so it never calls the API (pre-launch mode included). A visitor hasn't
// subscribed yet, so the plans step offers the free month.
const memberSteps = tourSteps({
  trialAvailable: true,
  categoryNames: landing.categories.items,
  memberName: landing.demo.counter.member,
})

type Audience = 'members' | 'businesses'

const audiences: readonly Audience[] = ['members', 'businesses']

// "Cómo funciona" for members (default) or for businesses; switching restarts the tour.
export function HowItWorksSection() {
  const [audience, setAudience] = useState<Audience>('members')
  const toolbar = (
    // oxlint-disable-next-line jsx-a11y/prefer-tag-over-role -- a group of two toggle buttons
    <div role="group" aria-label={audienceCopy.label} className="flex flex-wrap gap-2">
      {audiences.map((value) => (
        <ToggleChip
          key={value}
          label={audienceCopy[value]}
          pressed={audience === value}
          onClick={() => setAudience(value)}
        />
      ))}
    </div>
  )
  return (
    <Section>
      <WelcomeTour
        key={audience}
        steps={audience === 'members' ? memberSteps : businessTourSteps}
        headingId={sectionIds.howItWorks}
        titleLevel={2}
        toolbar={toolbar}
      />
    </Section>
  )
}
