import { Button } from '@/components/ui/Button'
import type { ButtonVariant } from '@/components/ui/buttonClasses'
import { sessionCopy } from '@/data/es-AR/session'

import { useSession } from './sessionContext'

interface SignInButtonProps {
  returnTo?: string
  variant?: ButtonVariant
  className?: string
}

export function SignInButton({ returnTo, variant = 'primary', className }: SignInButtonProps) {
  const { signIn } = useSession()
  return (
    <Button variant={variant} className={className} onClick={() => void signIn(returnTo)}>
      {sessionCopy.signIn}
    </Button>
  )
}
