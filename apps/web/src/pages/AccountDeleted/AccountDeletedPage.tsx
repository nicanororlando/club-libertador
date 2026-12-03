import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { accountDeletedCopy } from '@/data/es-AR/account'
import { paths } from '@/data/paths'

export default function AccountDeletedPage() {
  return (
    <>
      <title>{accountDeletedCopy.documentTitle}</title>
      <Section>
        <div className="flex flex-col items-start gap-6">
          <Heading level={2} as="h1">
            {accountDeletedCopy.title}
          </Heading>
          <p className="max-w-2xl text-lead text-ink-muted">{accountDeletedCopy.description}</p>
          <ButtonLink to={paths.home}>{accountDeletedCopy.action}</ButtonLink>
        </div>
      </Section>
    </>
  )
}
