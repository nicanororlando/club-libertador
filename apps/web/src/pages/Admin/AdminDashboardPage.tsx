import { CatalogStats } from '@/components/sections/admin/CatalogStats'
import { DashboardCard } from '@/components/sections/admin/DashboardCard'
import { MemberStats } from '@/components/sections/admin/MemberStats'
import { RedemptionStats } from '@/components/sections/admin/RedemptionStats'
import { Heading } from '@/components/ui/Heading'
import { adminCopy } from '@/data/es-AR/admin'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { insightsCopy } from '@/data/es-AR/insights'

const copy = adminCopy.dashboard

export default function AdminDashboardPage() {
  return (
    <>
      <title>{copy.documentTitle}</title>
      <div className="flex flex-col gap-8">
        <Heading level={2} as="h1">
          {copy.title}
        </Heading>
        <div className="grid gap-6 lg:grid-cols-2">
          <DashboardCard title={copy.memberStats.title}>
            <MemberStats />
          </DashboardCard>
          <DashboardCard title={adminCatalogCopy.stats.title}>
            <CatalogStats />
          </DashboardCard>
          <DashboardCard title={insightsCopy.stats.title}>
            <RedemptionStats />
          </DashboardCard>
        </div>
      </div>
    </>
  )
}
