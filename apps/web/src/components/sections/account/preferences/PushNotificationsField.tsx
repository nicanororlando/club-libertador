import { useId } from 'react'

import { accountCopy } from '@/data/es-AR/account'
import { usePushNotifications } from '@/features/preferences/usePushNotifications'
import type { PreferencesResponse } from '@/services/api-types'

const copy = accountCopy.preferences.notifications

// States where this browser can't take the opt-in; each explains why instead of the checkbox.
const blockedStates = ['install-required', 'unsupported'] as const

// "Avisarme de nuevas promociones": the browser asks for permission only when the member turns
// it on here (spec 20).
export function PushNotificationsField({ preferences }: { preferences: PreferencesResponse }) {
  const hintId = useId()
  const { state, problem, pending, setEnabled } = usePushNotifications(preferences)
  const blocked = (blockedStates as readonly string[]).includes(state)
  const note = state === 'checking' ? copy.checking : stateNote(state)

  return (
    <fieldset className="flex flex-col gap-2">
      <legend className="mb-2 font-medium text-ink">{copy.legend}</legend>
      {!blocked && (
        <label className="flex min-h-11 items-center gap-2 text-ink">
          <input
            type="checkbox"
            checked={state === 'on'}
            disabled={pending || (state !== 'on' && state !== 'off')}
            aria-describedby={hintId}
            onChange={(event) => setEnabled(event.target.checked)}
            className="size-5 accent-primary"
          />
          {copy.label}
        </label>
      )}
      <p id={hintId} className="text-ink-subtle">
        {copy.hint}
      </p>
      {note && <p className="text-ink-muted">{note}</p>}
      {state === 'on' && preferences.favoriteCategoryIds.length === 0 && (
        <p className="text-ink-muted">{copy.noFavorites}</p>
      )}
      {problem && (
        <p role="alert" className="text-error">
          {copy.problems[problem]}
        </p>
      )}
    </fieldset>
  )
}

function stateNote(state: string): string | undefined {
  return state in copy.states ? copy.states[state as keyof typeof copy.states] : undefined
}
