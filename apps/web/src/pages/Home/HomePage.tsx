import { PageLoading } from '@/components/layout/PageLoading'
import { Landing } from '@/components/sections/landing/Landing'
import { MemberHome } from '@/components/sections/member/MemberHome'
import { useSession } from '@/features/session/sessionContext'

// Visitors get the landing; signed-in members their home. While the session loads, neither: the
// landing would flash for members and ask for the plans.
export default function HomePage() {
  const { status } = useSession()
  if (status === 'loading') return <PageLoading />
  return status === 'authenticated' ? <MemberHome /> : <Landing />
}
