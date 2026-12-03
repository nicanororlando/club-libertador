import { CircleCheck } from 'lucide-react'
import { useEffect, useRef } from 'react'

import { Button } from '@/components/ui/Button'
import { landing } from '@/data/es-AR/landing'
import { formatTime } from '@/lib/format'

const copy = landing.demo.counter

interface CounterResultProps {
  redeemedAt: number
  onAgain: () => void
}

// The counter's green screen after a redemption (as RedemptionResultScreen), the same in every
// theme. It replaces the controls that were just used, so it takes the focus.
export function CounterResult({ redeemedAt, onAgain }: CounterResultProps) {
  const againRef = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    againRef.current?.focus()
  }, [])

  return (
    <div
      data-theme="light"
      className="flex grow flex-col items-center justify-center gap-2 bg-primary p-5 text-center text-surface"
    >
      <CircleCheck aria-hidden="true" className="size-20 enter-pop" strokeWidth={1.75} />
      <p className="text-subtitle">{copy.successTitle}</p>
      <p className="text-card-title">{copy.member}</p>
      <p>{copy.promotion}</p>
      <p className="text-surface-muted">{copy.time(formatTime(redeemedAt))}</p>
      <Button ref={againRef} variant="lime" onClick={onAgain} className="mt-4">
        {copy.again}
      </Button>
    </div>
  )
}
