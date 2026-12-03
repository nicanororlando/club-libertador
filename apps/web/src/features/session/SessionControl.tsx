import { useIsPrelaunch } from '@/app/runtimeConfig'
import { Badge } from '@/components/ui/Badge'
import { sessionCopy } from '@/data/es-AR/session'

import { ProfileMenu } from './ProfileMenu'
import { SignInButton } from './SignInButton'
import { useViewer } from './useViewer'

// The header's account area: "Muy pronto" before launch, "Ingresar" for visitors, the profile
// menu for members.
export function SessionControl() {
  const prelaunch = useIsPrelaunch()
  const viewer = useViewer()
  if (prelaunch) return <Badge tone="lime">{sessionCopy.comingSoon}</Badge>
  switch (viewer.kind) {
    case 'anonymous':
      return <SignInButton />
    case 'member':
      return <ProfileMenu name={viewer.me.displayName || sessionCopy.defaultName} />
    case 'error':
      return <ProfileMenu name={sessionCopy.defaultName} />
    case 'loading':
      return null
  }
}
