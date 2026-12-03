import { LegalDocument } from '@/components/sections/legal/LegalDocument'
import { terms } from '@/data/es-AR/legal'

export default function TermsPage() {
  return <LegalDocument content={terms} />
}
