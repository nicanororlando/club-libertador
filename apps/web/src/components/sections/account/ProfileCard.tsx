import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { accountCopy } from '@/data/es-AR/account'
import type { MeResponse } from '@/services/api-types'

const copy = accountCopy.profile

// Name and email are read-only here; they're edited in the identity provider.
export function ProfileCard({ me }: { me: MeResponse }) {
  return (
    <Card className="flex flex-col gap-4">
      <Heading level={4} as="h2">
        {copy.title}
      </Heading>
      <dl className="grid gap-4 sm:grid-cols-2">
        <div>
          <dt className="text-ink-subtle">{copy.name}</dt>
          <dd className="text-ink">{me.displayName}</dd>
        </div>
        <div>
          <dt className="text-ink-subtle">{copy.email}</dt>
          <dd className="break-all text-ink">{me.email}</dd>
        </div>
      </dl>
      <p className="text-ink-muted">{copy.note}</p>
    </Card>
  )
}
