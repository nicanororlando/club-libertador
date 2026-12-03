import { useId, useState } from 'react'

import { Button } from '@/components/ui/Button'
import { Tabs, type TabItem } from '@/components/ui/Tabs'
import { signInCopy } from '@/data/es-AR/signIn'
import type { LocalSignIn } from '@/features/session/localSignIn'

import type { CredentialsMode } from './credentials'
import { CredentialsForm } from './CredentialsForm'

const copy = signInCopy

const tabs: readonly TabItem<CredentialsMode>[] = [
  { id: 'signIn', label: copy.tabs.signIn },
  { id: 'signUp', label: copy.tabs.signUp },
]

// Google sign-in comes with Auth0 (its `google-oauth2` connection); locally it's announced only.
function GoogleButton() {
  const hintId = useId()
  return (
    <div className="flex flex-col items-center gap-2">
      <Button variant="outline" className="w-full" disabled aria-describedby={hintId}>
        {copy.google.action}
      </Button>
      <p id={hintId} className="text-ink-subtle">
        {copy.google.unavailable}
      </p>
    </div>
  )
}

export function SignInPanel({ localSignIn }: { localSignIn: LocalSignIn }) {
  const [mode, setMode] = useState<CredentialsMode>('signIn')
  return (
    <div className="flex flex-col gap-6">
      <Tabs label={copy.tabsLabel} tabs={tabs} selected={mode} onSelect={setMode}>
        <CredentialsForm key={mode} mode={mode} localSignIn={localSignIn} />
      </Tabs>
      <p className="flex items-center gap-4 text-ink-subtle before:h-px before:flex-1 before:bg-border after:h-px after:flex-1 after:bg-border">
        {copy.divider}
      </p>
      <GoogleButton />
    </div>
  )
}
