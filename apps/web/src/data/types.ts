export type NavIcon = 'home' | 'plans' | 'credential' | 'business' | 'admin'

// Who sees a navigation item: everyone, visitors who aren't signed in, members, members whose
// membership gives access (verified email), members with a business plan, or administrators.
export type NavAudience = 'everyone' | 'visitor' | 'member' | 'entitled' | 'business' | 'admin'

export interface LinkItem {
  id: string
  label: string
  to: string
}

export interface NavItem extends LinkItem {
  icon: NavIcon
  audience: NavAudience
}

export interface StepItem {
  id: string
  title: string
  description: string
}

export interface LegalSection {
  id: string
  heading: string
  paragraphs: readonly string[]
}

export interface LegalDocumentContent {
  documentTitle: string
  description: string
  title: string
  // ISO 8601 date of the last change.
  lastUpdated: string
  sections: readonly LegalSection[]
}

export interface PlanTeaserItem {
  code: 'CUSTOMER' | 'BUSINESS' | 'PREMIUM'
  displayName: string
  priceArs: number
}
