import { Navigate } from 'react-router'

import { PageLoading } from '@/components/layout/PageLoading'
import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { sessionCopy } from '@/data/es-AR/session'
import { paths } from '@/data/paths'
import { useSession } from '@/features/session/sessionContext'

const copy = sessionCopy.callback

// Auth0 returns here after sign-in; the provider has already exchanged the code, so this page
// only sends the member back to where the sign-in started.
export default function CallbackPage() {
  const { status, error, returnTo, signIn } = useSession()

  if (error) {
    return (
      <>
        <title>{copy.documentTitle}</title>
        <Section>
          <div className="flex flex-col items-start gap-6">
            <Heading level={2} as="h1">
              {copy.errorTitle}
            </Heading>
            <p className="text-lead text-ink-muted">{copy.errorDescription}</p>
            <Button onClick={() => void signIn(paths.home)}>{copy.retry}</Button>
          </div>
        </Section>
      </>
    )
  }
  if (status === 'loading') {
    return (
      <>
        <title>{copy.documentTitle}</title>
        <PageLoading label={copy.loading} />
      </>
    )
  }
  return <Navigate to={returnTo ?? paths.home} replace />
}
