import { WifiOff } from 'lucide-react'
import type { ReactNode } from 'react'

import { Button } from '@/components/ui/Button'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { credentialCopy as copy } from '@/data/es-AR/credential'
import { paths } from '@/data/paths'

function Notice({
  title,
  description,
  children,
}: {
  title: string
  description: string
  children?: ReactNode
}) {
  return (
    <div role="alert" className="flex flex-col items-center gap-4 text-center">
      <Heading level={4} as="h2">
        {title}
      </Heading>
      <p className="text-ink-muted">{description}</p>
      {children}
    </div>
  )
}

// The membership doesn't give access (403 subscription_required): nothing to show at the counter.
export function NotEntitledNotice() {
  return (
    <Notice title={copy.notEntitled.title} description={copy.notEntitled.description}>
      <ButtonLink to={paths.membership}>{copy.notEntitled.action}</ButtonLink>
    </Notice>
  )
}

export function UnverifiedNotice() {
  return (
    <Notice title={copy.unverified.title} description={copy.unverified.description}>
      <ButtonLink to={paths.verifyEmail}>{copy.unverified.action}</ButtonLink>
    </Notice>
  )
}

// The last credential expired without a connection to renew it; it renews once back online.
export function OfflineNotice() {
  return (
    <Notice title={copy.offline.title} description={copy.offline.description}>
      <WifiOff aria-hidden="true" className="size-10 text-ink-subtle" />
    </Notice>
  )
}

export function CredentialErrorNotice({
  rateLimited,
  onRetry,
}: {
  rateLimited: boolean
  onRetry: () => void
}) {
  return (
    <Notice
      title={copy.error.title}
      description={rateLimited ? copy.error.rateLimited : copy.error.description}
    >
      <Button variant="outline" onClick={onRetry}>
        {copy.error.retry}
      </Button>
    </Notice>
  )
}
