import { Badge } from '@/components/ui/Badge'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { legalCopy } from '@/data/es-AR/legal'
import type { LegalDocumentContent } from '@/data/types'
import { formatDate } from '@/lib/format'

// A static legal text (terms, privacy), marked as a draft until the owner reviews it (spec 23).
export function LegalDocument({ content }: { content: LegalDocumentContent }) {
  return (
    <>
      <title>{content.documentTitle}</title>
      <meta name="description" content={content.description} />
      <Section containerSize="site">
        <article className="flex max-w-3xl flex-col gap-10">
          <header className="flex flex-col items-start gap-4">
            <Badge tone="neutral">{legalCopy.draft}</Badge>
            <Heading level={2} as="h1">
              {content.title}
            </Heading>
            <p className="text-ink-muted">{legalCopy.draftNotice}</p>
            <p className="text-ink-subtle">
              {legalCopy.lastUpdated(formatDate(`${content.lastUpdated}T12:00:00Z`))}
            </p>
          </header>
          {content.sections.map((section) => (
            <section key={section.id} aria-labelledby={`legal-${section.id}`}>
              <Heading level={3} as="h2" id={`legal-${section.id}`}>
                {section.heading}
              </Heading>
              <div className="mt-4 flex flex-col gap-4 text-ink-muted">
                {section.paragraphs.map((paragraph) => (
                  <p key={paragraph}>{paragraph}</p>
                ))}
              </div>
            </section>
          ))}
        </article>
      </Section>
    </>
  )
}
