import { PartyPopper } from 'lucide-react'
import { useId } from 'react'

import { Button } from '@/components/ui/Button'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { paths } from '@/data/paths'

const copy = welcomeCopy.memberCard

// The first visits with access: three tips and the credential, until the member closes it.
export function MemberWelcomeCard({ onDismiss }: { onDismiss: () => void }) {
  const headingId = useId()
  return (
    <section aria-labelledby={headingId}>
      <Card className="flex flex-col gap-5 border-primary bg-primary-soft">
        <div className="flex items-center gap-3">
          <PartyPopper aria-hidden="true" className="size-8 shrink-0 text-primary" />
          <Heading level={4} as="h2" id={headingId}>
            {copy.title}
          </Heading>
        </div>
        <p className="text-ink">{copy.lead}</p>
        <ul className="grid gap-4 md:grid-cols-3">
          {copy.tips.map((tip) => (
            <li key={tip.id} className="flex flex-col gap-1">
              <span className="font-medium text-ink">{tip.title}</span>
              <span className="text-ink-muted">{tip.description}</span>
            </li>
          ))}
        </ul>
        <div className="flex flex-wrap gap-3">
          <ButtonLink to={paths.credential}>{copy.showCredential}</ButtonLink>
          <Button variant="outline" onClick={onDismiss}>
            {copy.dismiss}
          </Button>
        </div>
      </Card>
    </section>
  )
}
