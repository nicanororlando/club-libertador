import { useId } from 'react'

import { FaqList } from '@/components/ui/FaqList'
import { Heading } from '@/components/ui/Heading'
import { welcomeCopy } from '@/data/es-AR/welcome'

const copy = welcomeCopy.faq

export function WelcomeFaq() {
  const headingId = useId()
  return (
    <section aria-labelledby={headingId} className="flex max-w-3xl flex-col gap-4">
      <Heading level={4} as="h2" id={headingId}>
        {copy.title}
      </Heading>
      <FaqList items={copy.items} />
    </section>
  )
}
