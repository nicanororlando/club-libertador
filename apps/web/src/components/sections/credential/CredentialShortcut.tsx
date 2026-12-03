import { QrCode } from 'lucide-react'

import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { credentialCopy } from '@/data/es-AR/credential'
import { paths } from '@/data/paths'

const copy = credentialCopy.shortcut

// One tap from the member home to the live credential (spec 17).
export function CredentialShortcut() {
  return (
    <Card className="flex flex-wrap items-center gap-4 border-primary bg-primary-soft">
      <QrCode aria-hidden="true" className="size-8 shrink-0 text-primary" />
      <div className="flex min-w-48 flex-1 flex-col gap-1">
        <Heading level={4} as="h2">
          {copy.title}
        </Heading>
        <p className="text-ink">{copy.description}</p>
      </div>
      <ButtonLink to={paths.credential}>{copy.action}</ButtonLink>
    </Card>
  )
}
