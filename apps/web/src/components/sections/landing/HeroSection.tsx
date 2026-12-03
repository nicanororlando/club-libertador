import { ArrowDown, Check } from 'lucide-react'

import { Badge } from '@/components/ui/Badge'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { GlowPanel } from '@/components/ui/GlowPanel'
import { Heading } from '@/components/ui/Heading'
import { PhoneFrame } from '@/components/ui/PhoneFrame'
import { exampleCredentialWords, landing } from '@/data/es-AR/landing'
import { paths } from '@/data/paths'
import { sectionIds } from '@/data/sectionIds'

import { ExampleCredentialScreen } from './ExampleCredentialScreen'

const { hero } = landing

const linkClasses =
  'inline-flex min-h-13 items-center gap-2 text-button text-surface underline decoration-lime decoration-2 underline-offset-4 focus-visible:outline-lime'

// Decorative on wide screens only: the demo right below shows the same credential, with a
// description for screen readers.
function HeroCredential() {
  return (
    <div aria-hidden="true" data-ring="still" className="hidden enter-slide lg:block">
      <PhoneFrame caption={hero.credentialCaption} tone="onDark" size="compact">
        <ExampleCredentialScreen words={exampleCredentialWords[0]} />
      </PhoneFrame>
    </div>
  )
}

export function HeroSection({ prelaunch }: { prelaunch: boolean }) {
  return (
    <div className="mx-auto max-w-wide pt-3 md:px-6 md:pt-6 lg:px-10">
      <GlowPanel>
        <div className="mx-auto grid max-w-site items-center gap-12 px-6 py-22 lg:grid-cols-[minmax(0,1fr)_auto] lg:px-10 lg:py-24">
          <div className="flex flex-col items-start gap-6">
            {prelaunch && <Badge tone="lime">{hero.prelaunchBadge}</Badge>}
            <p className="font-mono text-eyebrow text-lime uppercase">{hero.eyebrow}</p>
            <Heading level={1} className="max-w-3xl">
              {hero.title}
            </Heading>
            <p className="max-w-2xl text-lead text-primary-soft">
              {prelaunch ? hero.prelaunchLead : hero.lead}
            </p>
            <div className="flex flex-wrap items-center gap-x-6 gap-y-2">
              {prelaunch ? (
                <a href={landing.contactHref} className={linkClasses}>
                  {hero.contact}
                </a>
              ) : (
                <ButtonLink to={paths.plans} variant="lime">
                  {hero.action}
                </ButtonLink>
              )}
              <a href={`#${sectionIds.demo}`} className={linkClasses}>
                {hero.demoAction}
                <ArrowDown aria-hidden="true" className="size-5" />
              </a>
            </div>
            <ul className="flex flex-col gap-2 text-primary-soft sm:flex-row sm:flex-wrap sm:gap-x-6">
              {hero.facts.map((fact) => (
                <li key={fact} className="flex items-center gap-2">
                  <Check aria-hidden="true" className="size-4 shrink-0 text-lime" />
                  {fact}
                </li>
              ))}
            </ul>
          </div>
          <HeroCredential />
        </div>
      </GlowPanel>
    </div>
  )
}
