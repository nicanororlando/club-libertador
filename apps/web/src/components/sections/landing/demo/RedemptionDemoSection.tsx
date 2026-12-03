import { Heading } from '@/components/ui/Heading'
import { PhoneFrame } from '@/components/ui/PhoneFrame'
import { Section } from '@/components/ui/Section'
import { landing } from '@/data/es-AR/landing'
import { sectionIds } from '@/data/sectionIds'

import { ExampleCredentialScreen } from '../ExampleCredentialScreen'
import { CounterReady } from './CounterReady'
import { CounterResult } from './CounterResult'
import { useRedemptionDemo } from './useRedemptionDemo'

const copy = landing.demo

function statusMessage(redeemed: boolean, round: number): string {
  if (redeemed) return copy.status.redeemed
  return round > 0 ? copy.status.renewed : ''
}

// An interactive example of how a promotion is used: the member's credential on one phone and
// the shop's counter on the other. The visitor plays the shop.
export function RedemptionDemoSection() {
  const demo = useRedemptionDemo()
  const redeemed = demo.redeemedAt !== null
  return (
    <Section tone="subtle" aria-labelledby={sectionIds.demo}>
      <div className="grid items-center gap-12 lg:grid-cols-[minmax(0,1fr)_auto]">
        <div className="flex flex-col items-start gap-4">
          <p className="font-mono text-eyebrow text-primary uppercase">{copy.eyebrow}</p>
          <Heading level={2} id={sectionIds.demo}>
            {copy.title}
          </Heading>
          <p className="max-w-xl text-lead text-ink-muted">{copy.lead}</p>
          <p className="max-w-xl text-ink-subtle">{copy.note}</p>
        </div>
        <div
          data-ring="once"
          className="flex reveal-up flex-col items-center gap-8 sm:flex-row sm:items-stretch sm:justify-center"
        >
          <PhoneFrame caption={copy.memberPhone} size="compact">
            <ExampleCredentialScreen
              words={demo.words}
              variant={demo.round}
              used={redeemed}
              showNote
            />
          </PhoneFrame>
          <PhoneFrame caption={copy.counterPhone}>
            {demo.redeemedAt === null ? (
              <CounterReady
                wordsError={demo.wordsError}
                focusScan={demo.round > 0}
                onScan={demo.scan}
                onVerify={demo.verify}
                onWordsChange={demo.clearWordsError}
              />
            ) : (
              <CounterResult redeemedAt={demo.redeemedAt} onAgain={demo.renew} />
            )}
          </PhoneFrame>
        </div>
      </div>
      <output className="sr-only">{statusMessage(redeemed, demo.round)}</output>
    </Section>
  )
}
