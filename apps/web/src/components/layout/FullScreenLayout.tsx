import { Outlet } from 'react-router'

import { sectionIds } from '@/data/sectionIds'

// Pages shown on their own, without the site's header, navigation and footer (the credential).
export function FullScreenLayout() {
  return (
    <main id={sectionIds.mainContent} tabIndex={-1} className="min-h-dvh outline-none">
      <Outlet />
    </main>
  )
}
