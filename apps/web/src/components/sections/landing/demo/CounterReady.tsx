import { ScanLine } from 'lucide-react'
import { useEffect, useRef, type FormEvent } from 'react'

import { Button } from '@/components/ui/Button'
import { TextField } from '@/components/ui/TextField'
import { landing } from '@/data/es-AR/landing'

import type { WordsError } from './useRedemptionDemo'

const copy = landing.demo.counter

const WORDS_FIELD = 'words'
const WORDS_MAX_LENGTH = 40

const errorMessages: Record<WordsError, string> = {
  empty: copy.wordsEmpty,
  wrong: copy.wordsWrong,
}

interface CounterReadyProps {
  wordsError: WordsError | null
  // After "Probar de nuevo" the result screen is gone: focus goes back to the scan button.
  focusScan: boolean
  onScan: () => void
  // Returns false when the words aren't the credential's.
  onVerify: (words: string) => boolean
  onWordsChange: () => void
}

// The counter phone waiting for a member: "scan" the QR, or type the credential's two words.
export function CounterReady({
  wordsError,
  focusScan,
  onScan,
  onVerify,
  onWordsChange,
}: CounterReadyProps) {
  const scanRef = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    if (focusScan) scanRef.current?.focus()
  }, [focusScan])

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const field = event.currentTarget.elements.namedItem(WORDS_FIELD)
    if (field instanceof HTMLInputElement && !onVerify(field.value)) field.focus()
  }

  return (
    <div className="flex grow flex-col justify-center gap-5 p-5">
      <div className="flex flex-col items-center gap-3 text-center">
        <span className="flex size-12 items-center justify-center rounded-full bg-primary-soft text-primary">
          <ScanLine aria-hidden="true" className="size-6" />
        </span>
        <p className="font-medium text-ink">{copy.scanTitle}</p>
        <Button ref={scanRef} onClick={onScan} className="w-full">
          {copy.scan}
        </Button>
      </div>
      <form
        noValidate
        onSubmit={handleSubmit}
        className="flex flex-col gap-3 border-t border-border pt-5"
      >
        <TextField
          name={WORDS_FIELD}
          label={copy.wordsLabel}
          hint={wordsError ? undefined : copy.wordsHint}
          error={wordsError ? errorMessages[wordsError] : undefined}
          onChange={onWordsChange}
          maxLength={WORDS_MAX_LENGTH}
          autoComplete="off"
          autoCapitalize="none"
          autoCorrect="off"
          spellCheck={false}
          enterKeyHint="done"
        />
        <Button type="submit" variant="outline">
          {copy.verify}
        </Button>
      </form>
    </div>
  )
}
