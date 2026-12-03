import { useEffect, useRef } from 'react'

import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { sessionCopy } from '@/data/es-AR/session'

import { useSession } from './sessionContext'
import { SignInButton } from './SignInButton'

// Shown on a protected page to a visitor: starts the sign-in at once when it's available, and
// keeps a button (with the sign-in options) in case it isn't.
export function SignInPrompt({ returnTo }: { returnTo: string }) {
  const { signIn, signInAvailable } = useSession()
  const started = useRef(false)

  useEffect(() => {
    if (!signInAvailable || started.current) return
    started.current = true
    void signIn(returnTo)
  }, [signIn, signInAvailable, returnTo])

  const copy = sessionCopy.signInRequired
  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <div className="flex flex-col items-start gap-6">
          <Heading level={2} as="h1">
            {copy.title}
          </Heading>
          <p className="text-lead text-ink-muted">{copy.description}</p>
          <SignInButton returnTo={returnTo} />
          <p className="text-ink-subtle">{sessionCopy.signInHint}</p>
        </div>
      </Section>
    </>
  )
}
