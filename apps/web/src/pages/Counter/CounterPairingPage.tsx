import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'

import {
  pairingErrorMessage,
  validatePairing,
  type PairingField,
} from '@/components/sections/counter/counterForms'
import { usePairDevice } from '@/components/sections/counter/useCounterDevice'
import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { TextField } from '@/components/ui/TextField'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { paths } from '@/data/paths'
import { DEVICE_LIMITS } from '@/services/api-types'

const copy = redemptionCopy.pairing

// /mostrador/vincular (spec 18): pairs this phone with the owner's one-time code; the API keeps
// the pairing in an HttpOnly cookie, then the counter opens.
export default function CounterPairingPage() {
  const navigate = useNavigate()
  const pair = usePairDevice()
  const [code, setCode] = useState('')
  const [name, setName] = useState('')
  const [invalid, setInvalid] = useState<Partial<Record<PairingField, string>>>({})

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const found = validatePairing(code, name)
    setInvalid(found)
    const [first] = Object.keys(found)
    if (first) {
      event.currentTarget.querySelector<HTMLElement>(`[name="${first}"]`)?.focus()
      return
    }
    pair.mutate(
      { code: code.trim().toUpperCase(), name: name.trim() },
      {
        onSuccess: ({ businessName }) =>
          void navigate(paths.counter, {
            replace: true,
            state: { notice: copy.done(businessName) },
          }),
      },
    )
  }

  return (
    <>
      <title>{copy.documentTitle}</title>
      <div className="mx-auto flex w-full max-w-md flex-col gap-6 px-6 pt-8 pb-safe-area">
        <Heading level={3} as="h1">
          {copy.title}
        </Heading>
        <p className="text-ink-muted">{copy.lead}</p>
        <form onSubmit={submit} noValidate className="flex flex-col gap-6">
          <TextField
            label={copy.code}
            name="code"
            value={code}
            hint={copy.codeHint}
            error={invalid.code}
            maxLength={DEVICE_LIMITS.codeMax}
            autoComplete="off"
            autoCapitalize="characters"
            autoCorrect="off"
            spellCheck={false}
            required
            className="[&_input]:font-mono [&_input]:text-subtitle [&_input]:uppercase"
            onChange={(event) => setCode(event.target.value)}
          />
          <TextField
            label={copy.name}
            name="name"
            value={name}
            hint={copy.nameHint}
            error={invalid.name}
            maxLength={DEVICE_LIMITS.nameMax}
            autoComplete="off"
            required
            onChange={(event) => setName(event.target.value)}
          />
          {pair.isError && (
            <p role="alert" className="text-error">
              {pairingErrorMessage(pair.error)}
            </p>
          )}
          <Button type="submit" disabled={pair.isPending}>
            {pair.isPending ? copy.pending : copy.submit}
          </Button>
        </form>
        <p className="text-ink-subtle">{copy.iphoneNote}</p>
      </div>
    </>
  )
}
