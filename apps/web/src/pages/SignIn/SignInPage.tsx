import { Navigate, useSearchParams } from 'react-router'

import { PageLoading } from '@/components/layout/PageLoading'
import { SignInPanel } from '@/components/sections/signIn/SignInPanel'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { signInCopy } from '@/data/es-AR/signIn'
import { paths } from '@/data/paths'
import { useLocalSignIn } from '@/features/session/localSignIn'
import { safeReturnTo } from '@/features/session/returnTo'
import { useSession } from '@/features/session/sessionContext'
import { SignInPrompt } from '@/features/session/SignInPrompt'

function useReturnTo(): string {
  const [searchParams] = useSearchParams()
  const returnTo = safeReturnTo(searchParams.get('returnTo'))
  return returnTo.startsWith(paths.signIn) ? paths.home : returnTo
}

// The local identity provider's sign-in page (DEC-010). With Auth0 this route only starts the
// Universal Login sign-in; a signed-in member goes back to where the sign-in started.
export default function SignInPage() {
  const { status } = useSession()
  const localSignIn = useLocalSignIn()
  const returnTo = useReturnTo()

  if (!localSignIn) return <SignInPrompt returnTo={returnTo} />
  if (status === 'loading') return <PageLoading />
  if (status === 'authenticated') return <Navigate to={returnTo} replace />
  return (
    <>
      <title>{signInCopy.documentTitle}</title>
      <Section tone="subtle">
        <Card className="mx-auto flex w-full max-w-md flex-col gap-6">
          <div className="flex flex-col gap-2">
            <Heading level={3} as="h1">
              {signInCopy.title}
            </Heading>
            <p className="text-ink-muted">{signInCopy.lead}</p>
          </div>
          <SignInPanel localSignIn={localSignIn} />
        </Card>
      </Section>
    </>
  )
}
