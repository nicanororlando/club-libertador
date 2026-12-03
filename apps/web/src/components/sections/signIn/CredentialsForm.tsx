import { useMutation } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'

import { Button } from '@/components/ui/Button'
import { TextField } from '@/components/ui/TextField'
import { signInCopy } from '@/data/es-AR/signIn'
import type { LocalSignIn } from '@/features/session/localSignIn'
import { DEV_AUTH_LIMITS } from '@/services/api-types'

import {
  credentialsErrorMessage,
  validateCredentials,
  type CredentialsErrors,
  type CredentialsField,
  type CredentialsMode,
  type CredentialsValues,
} from './credentials'

const copy = signInCopy

interface CredentialsFormProps {
  mode: CredentialsMode
  localSignIn: LocalSignIn
}

function send(localSignIn: LocalSignIn, mode: CredentialsMode, values: CredentialsValues) {
  const email = values.email.trim()
  if (mode === 'signIn') return localSignIn.signIn({ email, password: values.password })
  return localSignIn.signUp({ name: values.name.trim(), email, password: values.password })
}

// Email + password (and the name, to create an account). On success the session signs in and the
// page goes back to where the sign-in started.
export function CredentialsForm({ mode, localSignIn }: CredentialsFormProps) {
  const [values, setValues] = useState<CredentialsValues>({ name: '', email: '', password: '' })
  const [errors, setErrors] = useState<CredentialsErrors>({})
  const submission = useMutation({
    mutationFn: (sent: CredentialsValues) => send(localSignIn, mode, sent),
  })

  const update = (field: CredentialsField) => (value: string) => {
    setValues((current) => ({ ...current, [field]: value }))
    setErrors((current) => ({ ...current, [field]: undefined }))
  }

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const found = validateCredentials(values, mode)
    setErrors(found)
    const [firstInvalid] = Object.keys(found)
    if (firstInvalid) {
      event.currentTarget.querySelector<HTMLInputElement>(`[name="${firstInvalid}"]`)?.focus()
      return
    }
    submission.mutate(values)
  }

  return (
    <form onSubmit={submit} noValidate className="flex flex-col gap-5">
      {mode === 'signUp' && (
        <TextField
          label={copy.fields.name}
          name="name"
          value={values.name}
          onChange={(event) => update('name')(event.target.value)}
          error={errors.name}
          autoComplete="name"
          maxLength={DEV_AUTH_LIMITS.nameMax}
          required
        />
      )}
      <TextField
        label={copy.fields.email}
        name="email"
        type="email"
        value={values.email}
        onChange={(event) => update('email')(event.target.value)}
        error={errors.email}
        autoComplete={mode === 'signIn' ? 'username' : 'email'}
        maxLength={DEV_AUTH_LIMITS.emailMax}
        spellCheck={false}
        required
      />
      <TextField
        label={copy.fields.password}
        name="password"
        type="password"
        value={values.password}
        onChange={(event) => update('password')(event.target.value)}
        error={errors.password}
        hint={mode === 'signUp' ? copy.fields.passwordHint : undefined}
        autoComplete={mode === 'signIn' ? 'current-password' : 'new-password'}
        maxLength={DEV_AUTH_LIMITS.passwordMax}
        required
      />
      {submission.isError && (
        <p role="alert" className="text-error">
          {credentialsErrorMessage(submission.error)}
        </p>
      )}
      <Button type="submit" disabled={submission.isPending}>
        {submission.isPending ? copy.submit.pending : copy.submit[mode]}
      </Button>
    </form>
  )
}
