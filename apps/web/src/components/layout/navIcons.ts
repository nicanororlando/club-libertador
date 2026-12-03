import { House, QrCode, ShieldCheck, Store, Tags, type LucideIcon } from 'lucide-react'

import type { NavIcon } from '@/data/types'

export const navIcons: Record<NavIcon, LucideIcon> = {
  home: House,
  plans: Tags,
  credential: QrCode,
  business: Store,
  admin: ShieldCheck,
}
