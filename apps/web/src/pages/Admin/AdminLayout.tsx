import { Outlet } from 'react-router'

import { AdminNav } from '@/components/sections/admin/AdminNav'
import { Container } from '@/components/ui/Container'

// The admin area (its own lazy chunk, `admin` access): the section navigation and the section.
export default function AdminLayout() {
  return (
    <Container size="wide" className="py-10 md:flex md:gap-10 lg:py-14">
      <AdminNav />
      <div className="min-w-0 flex-1">
        <Outlet />
      </div>
    </Container>
  )
}
