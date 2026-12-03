import { BadgeCheck, QrCode, Tag, type LucideIcon } from 'lucide-react'

import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { StepNumber } from '@/components/ui/StepNumber'
import { landing } from '@/data/es-AR/landing'
import { sectionIds } from '@/data/sectionIds'

// By step id; a step without its own icon gets the tag.
const icons: Record<string, LucideIcon> = {
  suscribite: BadgeCheck,
  credencial: QrCode,
}

export function HowItWorksSection() {
  const { howItWorks } = landing
  return (
    <Section aria-labelledby={sectionIds.howItWorks}>
      <Heading level={2} id={sectionIds.howItWorks}>
        {howItWorks.title}
      </Heading>
      <ol className="mt-10 grid reveal-up gap-6 md:grid-cols-3">
        {howItWorks.steps.map((step, index) => {
          const Icon = icons[step.id] ?? Tag
          return (
            <Card as="li" key={step.id} className="flex flex-col gap-3">
              <div className="flex items-center justify-between">
                <span className="flex size-12 items-center justify-center rounded-control bg-primary-soft text-primary">
                  <Icon aria-hidden="true" className="size-6" />
                </span>
                <StepNumber index={index} />
              </div>
              <Heading level={4} as="h3">
                {step.title}
              </Heading>
              <p className="text-ink-muted">{step.description}</p>
            </Card>
          )
        })}
      </ol>
    </Section>
  )
}
