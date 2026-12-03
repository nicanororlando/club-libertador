import { DeleteAccountCard } from '@/components/sections/account/DeleteAccountCard'
import { ExportDataCard } from '@/components/sections/account/ExportDataCard'
import { PreferencesCard } from '@/components/sections/account/preferences/PreferencesCard'
import { ProfileCard } from '@/components/sections/account/ProfileCard'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { accountCopy } from '@/data/es-AR/account'
import { useViewer } from '@/features/session/useViewer'

export default function AccountPage() {
  const viewer = useViewer()
  // The `session` guard renders this page only for a resolved member.
  if (viewer.kind !== 'member') return null
  return (
    <>
      <title>{accountCopy.documentTitle}</title>
      <Section>
        <div className="flex max-w-3xl flex-col gap-6">
          <Heading level={2} as="h1">
            {accountCopy.title}
          </Heading>
          <ProfileCard me={viewer.me} />
          <PreferencesCard />
          <ExportDataCard />
          <DeleteAccountCard />
        </div>
      </Section>
    </>
  )
}
