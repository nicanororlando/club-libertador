import {
  GraduationCap,
  Hammer,
  HeartPulse,
  QrCode,
  Scissors,
  Shirt,
  ShoppingCart,
  Smartphone,
  Ticket,
  UtensilsCrossed,
  Wrench,
  type LucideIcon,
} from 'lucide-react'
import { useState } from 'react'

import { Badge } from '@/components/ui/Badge'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { ToggleChip } from '@/components/ui/ToggleChip'
import { landing } from '@/data/es-AR/landing'
import { cn } from '@/lib/cn'
import { sectionIds } from '@/data/sectionIds'

const copy = landing.categories

type CategoryExample = (typeof copy.examples)[number]

const icons: Record<CategoryExample['category'], LucideIcon> = {
  Supermercados: ShoppingCart,
  Restaurantes: UtensilsCrossed,
  Indumentaria: Shirt,
  Salud: HeartPulse,
  Servicios: Wrench,
  Ferreterías: Hammer,
  Belleza: Scissors,
  Tecnología: Smartphone,
  Educación: GraduationCap,
  Entretenimiento: Ticket,
}

// How a promotion looks to a member, with a generic benefit: an example, never a real business.
function ExamplePromotion({ example, entering }: { example: CategoryExample; entering: boolean }) {
  const Icon = icons[example.category]
  return (
    <article
      className={cn(
        'overflow-hidden rounded-card border border-border bg-surface shadow-card',
        entering && 'enter-rise',
      )}
    >
      <div className="relative flex h-44 items-center justify-center bg-linear-to-br from-primary-soft to-teal-soft text-primary">
        <Icon aria-hidden="true" className="size-16" strokeWidth={1.5} />
        <Badge tone="lime" className="absolute top-4 right-4">
          {copy.example}
        </Badge>
      </div>
      <div className="flex flex-col items-start gap-2 p-6">
        <Badge tone="teal">{example.category}</Badge>
        <Heading level={3} className="min-h-15 sm:min-h-0">
          {example.benefit}
        </Heading>
        <p className="text-ink-muted">{copy.business}</p>
        <p className="mt-2 flex items-center gap-2 font-medium text-primary">
          <QrCode aria-hidden="true" className="size-5 shrink-0" />
          {copy.howToUse}
        </p>
      </div>
    </article>
  )
}

// The club's categories as a small explorer: choosing one shows an example promotion.
export function CategoriesSection() {
  const [selected, setSelected] = useState<CategoryExample>(copy.examples[0])
  // The first example is there when the page loads; only the ones the visitor chooses rise in.
  const [chosen, setChosen] = useState(false)

  function choose(example: CategoryExample) {
    setSelected(example)
    setChosen(true)
  }
  return (
    <Section aria-labelledby={sectionIds.categories}>
      <div className="grid items-start gap-12 lg:grid-cols-2">
        <div>
          <Heading level={2} id={sectionIds.categories}>
            {copy.title}
          </Heading>
          <p className="mt-4 max-w-2xl text-lead text-ink-muted">{copy.lead}</p>
          <fieldset className="mt-8 min-w-0">
            <legend className="mb-3 font-medium text-ink">{copy.legend}</legend>
            <div className="flex flex-wrap gap-2">
              {copy.examples.map((example) => (
                <ToggleChip
                  key={example.category}
                  label={example.category}
                  pressed={example === selected}
                  onClick={() => choose(example)}
                />
              ))}
            </div>
          </fieldset>
        </div>
        <div className="flex reveal-up flex-col gap-3">
          <div aria-live="polite">
            <ExamplePromotion key={selected.category} example={selected} entering={chosen} />
          </div>
          <p className="text-ink-subtle">{copy.disclaimer}</p>
        </div>
      </div>
    </Section>
  )
}
