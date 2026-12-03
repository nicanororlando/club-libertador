import { FaqList } from '@/components/ui/FaqList'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { landing } from '@/data/es-AR/landing'
import { sectionIds } from '@/data/sectionIds'

export function FaqSection() {
  const { faq } = landing
  return (
    <Section tone="subtle" aria-labelledby={sectionIds.faq}>
      <div className="grid gap-10 lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)]">
        <Heading level={2} id={sectionIds.faq}>
          {faq.title}
        </Heading>
        <div className="reveal-up">
          <FaqList items={faq.items} />
        </div>
      </div>
    </Section>
  )
}
