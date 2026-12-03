import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { notFound } from '@/data/es-AR/notFound'

export default function NotFoundPage() {
  return (
    <>
      <title>{notFound.documentTitle}</title>
      <Section>
        <div className="flex flex-col items-start gap-6">
          <p className="font-mono text-eyebrow text-primary uppercase">{notFound.eyebrow}</p>
          <Heading level={2} as="h1">
            {notFound.title}
          </Heading>
          <p className="max-w-2xl text-lead text-ink-muted">{notFound.description}</p>
          <ButtonLink to="/">{notFound.action}</ButtonLink>
        </div>
      </Section>
    </>
  )
}
