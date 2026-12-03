import { ButtonLink } from '@/components/ui/ButtonLink'
import { GlowPanel } from '@/components/ui/GlowPanel'
import { Heading } from '@/components/ui/Heading'
import { landing } from '@/data/es-AR/landing'
import { paths } from '@/data/paths'
import { sectionIds } from '@/data/sectionIds'

// The closing call to action, in the same panel as the hero.
export function ClosingSection({ prelaunch }: { prelaunch: boolean }) {
  const { closing } = landing
  return (
    <section
      aria-labelledby={sectionIds.closing}
      className="mx-auto max-w-wide pt-22 pb-12 md:px-6 lg:px-10 lg:pt-30 lg:pb-16"
    >
      <GlowPanel>
        <div className="mx-auto flex max-w-site flex-col items-center gap-6 px-6 py-22 text-center lg:py-24">
          <Heading level={2} id={sectionIds.closing}>
            {closing.title}
          </Heading>
          <p className="max-w-2xl text-lead text-primary-soft">
            {prelaunch ? closing.prelaunchLead : closing.lead}
          </p>
          {prelaunch ? (
            <a
              href={landing.contactHref}
              className="text-button text-lime underline underline-offset-4 focus-visible:outline-lime"
            >
              {closing.contact}
            </a>
          ) : (
            <ButtonLink to={paths.plans} variant="lime">
              {closing.action}
            </ButtonLink>
          )}
        </div>
      </GlowPanel>
    </section>
  )
}
