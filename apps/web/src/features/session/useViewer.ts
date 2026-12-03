import { ApiError } from '@/services/http'

import type { Viewer } from './access'
import { useSession } from './sessionContext'
import { useMe } from './useMe'

export function useViewer(): Viewer {
  const { status } = useSession()
  const me = useMe()
  if (status === 'loading') return { kind: 'loading' }
  if (status === 'anonymous') return { kind: 'anonymous' }
  if (me.data) return { kind: 'member', me: me.data }
  // A rejected token sends the member to sign in again (http.ts); keep waiting meanwhile.
  if (me.isError && !(me.error instanceof ApiError && me.error.status === 401)) {
    return { kind: 'error', error: me.error }
  }
  return { kind: 'loading' }
}
