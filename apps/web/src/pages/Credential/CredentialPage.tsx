import { X } from 'lucide-react'
import { Link } from 'react-router'

import { PageLoading } from '@/components/layout/PageLoading'
import {
  CredentialErrorNotice,
  NotEntitledNotice,
  OfflineNotice,
  UnverifiedNotice,
} from '@/components/sections/credential/CredentialNotices'
import { CredentialView } from '@/components/sections/credential/CredentialView'
import { useLiveCredential } from '@/components/sections/credential/useLiveCredential'
import { Heading } from '@/components/ui/Heading'
import { credentialCopy as copy } from '@/data/es-AR/credential'
import { paths } from '@/data/paths'
import { useViewer } from '@/features/session/useViewer'
import { useNow } from '@/hooks/useNow'
import { useWakeLock } from '@/hooks/useWakeLock'

function LiveCredential() {
  const now = useNow()
  const live = useLiveCredential(now)
  useWakeLock()

  switch (live.kind) {
    case 'loading':
      return <PageLoading label={copy.loading} />
    case 'ready':
      return (
        <CredentialView
          credential={live.credential}
          now={now}
          refreshIn={live.refreshIn}
          reconnecting={live.reconnecting}
        />
      )
    case 'notEntitled':
      return <NotEntitledNotice />
    case 'unverified':
      return <UnverifiedNotice />
    case 'offline':
      return <OfflineNotice />
    case 'error':
      return <CredentialErrorNotice rateLimited={live.rateLimited} onRetry={live.retry} />
  }
}

function CredentialContent() {
  const viewer = useViewer()
  // The `session` guard renders this page only for a resolved member.
  if (viewer.kind !== 'member') return null
  if (!viewer.me.emailVerified) return <UnverifiedNotice />
  // The API answers the same (403 subscription_required); admins need a membership too.
  if (!viewer.me.entitled) return <NotEntitledNotice />
  return <LiveCredential />
}

// /credencial (spec 17): the live credential, full screen and without the site's navigation.
export default function CredentialPage() {
  return (
    <>
      <title>{copy.documentTitle}</title>
      <div className="mx-auto flex min-h-dvh w-full max-w-md flex-col gap-6 px-6 pt-6 pb-safe-area">
        <div className="flex items-center justify-between gap-4">
          <Heading level={3} as="h1">
            {copy.title}
          </Heading>
          <Link
            to={paths.home}
            aria-label={copy.close}
            className="inline-flex size-11 items-center justify-center rounded-control text-ink-muted hover:bg-surface-muted hover:text-ink"
          >
            <X aria-hidden="true" className="size-6" />
          </Link>
        </div>
        <CredentialContent />
      </div>
    </>
  )
}
