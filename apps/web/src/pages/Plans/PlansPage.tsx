import { PlanList } from '@/components/sections/plans/PlanList'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { plansCopy } from '@/data/es-AR/plans'

export default function PlansPage() {
  return (
    <>
      <title>{plansCopy.documentTitle}</title>
      <meta name="description" content={plansCopy.description} />
      <Section>
        <div className="flex flex-col gap-4">
          <p className="font-mono text-eyebrow text-primary uppercase">{plansCopy.eyebrow}</p>
          <Heading level={2} as="h1">
            {plansCopy.title}
          </Heading>
          <p className="max-w-2xl text-lead text-ink-muted">{plansCopy.lead}</p>
        </div>
        <div className="mt-10">
          <PlanList />
        </div>
      </Section>
    </>
  )
}
