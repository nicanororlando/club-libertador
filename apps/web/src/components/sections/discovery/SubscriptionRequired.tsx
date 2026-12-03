import { Card } from '@/components/ui/Card'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { paths } from '@/data/paths'

const copy = discoveryCopy.subscriptionRequired

// Members without an active membership: the promotions are for members.
export function SubscriptionRequired({ headingLevel = 'h2' }: { headingLevel?: 'h1' | 'h2' }) {
  return (
    <Card className="flex flex-col items-start gap-4">
      <Heading level={4} as={headingLevel}>
        {copy.title}
      </Heading>
      <p className="text-ink-muted">{copy.description}</p>
      <ButtonLink to={paths.plans}>{copy.action}</ButtonLink>
    </Card>
  )
}
