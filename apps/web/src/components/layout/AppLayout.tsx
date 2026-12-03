import { Outlet } from 'react-router'

import { sectionIds } from '@/data/sectionIds'
import { SessionNoticeBanner } from '@/features/session/SessionNoticeBanner'

import { Footer } from './Footer'
import { Header } from './Header'
import { MobileNav } from './MobileNav'
import { SkipLink } from './SkipLink'

export function AppLayout() {
  return (
    <div className="flex min-h-dvh flex-col pb-safe-nav md:pb-0">
      <SkipLink />
      <Header />
      <SessionNoticeBanner />
      {/* At least a screen tall, so the footer starts below the fold and doesn't shift (CLS)
          when a page's content replaces its loading state. */}
      <main id={sectionIds.mainContent} tabIndex={-1} className="min-h-dvh flex-1 outline-none">
        <Outlet />
      </main>
      <Footer />
      <MobileNav />
    </div>
  )
}
