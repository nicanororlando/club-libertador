import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { accountCopy } from '@/data/es-AR/account'
import { usePreferences, useSavePreferences } from '@/features/preferences/usePreferences'
import type { PreferencesResponse } from '@/services/api-types'

import { AppearanceFields } from './AppearanceFields'
import { FavoriteCategoriesField } from './FavoriteCategoriesField'
import { PushNotificationsField } from './PushNotificationsField'

const copy = accountCopy.preferences

// Every change applies at once and saves on its own (no submit button).
function PreferencesForm({ preferences }: { preferences: PreferencesResponse }) {
  const save = useSavePreferences()
  const change = (patch: Partial<PreferencesResponse>) => save.mutate({ ...preferences, ...patch })
  return (
    <>
      <AppearanceFields
        theme={preferences.theme}
        textSize={preferences.textSize}
        onThemeChange={(theme) => change({ theme })}
        onTextSizeChange={(textSize) => change({ textSize })}
      />
      <FavoriteCategoriesField
        selected={preferences.favoriteCategoryIds}
        onChange={(favoriteCategoryIds) => change({ favoriteCategoryIds })}
      />
      <PushNotificationsField preferences={preferences} />
      <output className="text-ink-muted">{save.isSuccess ? copy.saved : ''}</output>
      {save.isError && (
        <p role="alert" className="text-error">
          {copy.saveError}
        </p>
      )}
    </>
  )
}

export function PreferencesCard() {
  const preferences = usePreferences()
  return (
    <Card className="flex flex-col gap-6">
      <div className="flex flex-col gap-2">
        <Heading level={4} as="h2">
          {copy.title}
        </Heading>
        <p className="text-ink-muted">{copy.description}</p>
      </div>
      {preferences.isError && (
        <LoadError
          message={copy.loadError}
          retryLabel={copy.retry}
          onRetry={() => void preferences.refetch()}
        />
      )}
      {preferences.isPending && <p className="text-ink-muted">{copy.loading}</p>}
      {preferences.data && <PreferencesForm preferences={preferences.data} />}
    </Card>
  )
}
