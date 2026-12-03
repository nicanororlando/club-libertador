import { useState, type FormEvent } from 'react'

import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { TextField } from '@/components/ui/TextField'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { DEVICE_LIMITS } from '@/services/api-types'

import { wordsFrom } from './counterForms'
import type { RedemptionOutcome } from './RedemptionResultScreen'
import { useRedeemWords } from './useCounterDevice'

const copy = redemptionCopy.counter

const wordInputProps = {
  maxLength: DEVICE_LIMITS.wordMax,
  autoComplete: 'off',
  autoCapitalize: 'none',
  autoCorrect: 'off',
  spellCheck: false,
  required: true,
} as const

// The fallback when the camera can't read the QR: the two words of the member's credential.
export function WordsForm({ onOutcome }: { onOutcome: (outcome: RedemptionOutcome) => void }) {
  const [first, setFirst] = useState('')
  const [second, setSecond] = useState('')
  const [invalid, setInvalid] = useState(false)
  const verify = useRedeemWords()

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const words = wordsFrom(first, second)
    setInvalid(!words)
    if (!words) return
    verify.mutate(words, {
      onSuccess: (result) => onOutcome({ kind: 'success', result }),
      onError: (error) => onOutcome({ kind: 'failure', error }),
    })
  }

  return (
    <Card as="article" className="flex flex-col gap-4">
      <Heading level={4} as="h2">
        {copy.wordsTitle}
      </Heading>
      <p className="text-ink-muted">{copy.wordsDescription}</p>
      <form onSubmit={submit} noValidate className="flex flex-col gap-4">
        <div className="grid gap-4 sm:grid-cols-2">
          <TextField
            label={copy.firstWord}
            name="firstWord"
            value={first}
            error={invalid ? copy.wordsInvalid : undefined}
            onChange={(event) => setFirst(event.target.value)}
            {...wordInputProps}
          />
          <TextField
            label={copy.secondWord}
            name="secondWord"
            value={second}
            onChange={(event) => setSecond(event.target.value)}
            {...wordInputProps}
          />
        </div>
        <Button type="submit" disabled={verify.isPending}>
          {verify.isPending ? copy.verifying : copy.verify}
        </Button>
      </form>
    </Card>
  )
}
