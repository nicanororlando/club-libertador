import { ChartColumn, Megaphone, ScanLine, type LucideIcon } from 'lucide-react'

import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { landing } from '@/data/es-AR/landing'
import { paths } from '@/data/paths'
import { sectionIds } from '@/data/sectionIds'

// By benefit id; a benefit without its own icon gets the megaphone.
const icons: Record<string, LucideIcon> = {
  mostrador: ScanLine,
  resultados: ChartColumn,
}

export function BusinessesSection({ prelaunch }: { prelaunch: boolean }) {
  const { businesses } = landing
  return (
    <Section aria-labelledby={sectionIds.businesses}>
      <div className="grid reveal-up items-center gap-10 rounded-card bg-teal-soft p-8 lg:grid-cols-2 lg:p-12">
        <div className="flex flex-col items-start gap-6">
          <Heading level={2} id={sectionIds.businesses} className="text-teal">
            {businesses.title}
          </Heading>
          <p className="max-w-2xl text-lead text-teal">{businesses.description}</p>
          {prelaunch ? (
            <a href={landing.contactHref} className="text-teal underline underline-offset-4">
              {businesses.prelaunchAction}
            </a>
          ) : (
            <ButtonLink to={paths.plans} variant="outline">
              {businesses.action}
            </ButtonLink>
          )}
        </div>
        <ul className="flex flex-col gap-5">
          {businesses.benefits.map((benefit) => {
            const Icon = icons[benefit.id] ?? Megaphone
            return (
              <li key={benefit.id} className="flex gap-4">
                <span className="flex size-12 shrink-0 items-center justify-center rounded-control bg-surface text-teal">
                  <Icon aria-hidden="true" className="size-6" />
                </span>
                <div>
                  <p className="font-medium text-ink">{benefit.title}</p>
                  <p className="text-ink-muted">{benefit.description}</p>
                </div>
              </li>
            )
          })}
        </ul>
      </div>
    </Section>
  )
}
