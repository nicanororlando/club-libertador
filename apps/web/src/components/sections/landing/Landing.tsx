import { useIsPrelaunch } from '@/app/runtimeConfig'
import { landing } from '@/data/es-AR/landing'

import { BusinessesSection } from './BusinessesSection'
import { CategoriesSection } from './CategoriesSection'
import { ClosingSection } from './ClosingSection'
import { RedemptionDemoSection } from './demo/RedemptionDemoSection'
import { FaqSection } from './FaqSection'
import { HeroSection } from './HeroSection'
import { HowItWorksSection } from './HowItWorksSection'
import { PlansTeaserSection } from './PlansTeaserSection'

// The public landing page; in pre-launch mode it uses static copy only and never calls /api.
export function Landing() {
  const prelaunch = useIsPrelaunch()
  return (
    <>
      <title>{landing.documentTitle}</title>
      <meta name="description" content={landing.description} />
      <HeroSection prelaunch={prelaunch} />
      <HowItWorksSection />
      <RedemptionDemoSection />
      <CategoriesSection />
      <PlansTeaserSection prelaunch={prelaunch} />
      <BusinessesSection prelaunch={prelaunch} />
      <FaqSection />
      <ClosingSection prelaunch={prelaunch} />
    </>
  )
}
