import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'

import type { PreferencesResponse } from '@/services/api-types'
import { ApiError } from '@/services/http'
import { preferencesKeys } from '@/services/preferences'
import {
  deletePushSubscription,
  getPushPublicKey,
  pushKeys,
  registerPushSubscription,
} from '@/services/push'

import {
  applicationServerKey,
  detectPushSupport,
  subscriptionRequest,
  type PushSupport,
} from './pushSupport'
import { useSavePreferences } from './usePreferences'

// This browser's state for "Avisarme de nuevas promociones".
export type PushState =
  'checking' | 'unsupported' | 'install-required' | 'unavailable' | 'denied' | 'off' | 'on'

export type PushProblem = 'enable_failed' | 'disable_failed' | 'unavailable' | 'not_allowed'

interface PushDevice {
  // Missing while no service worker controls the app (for example the dev server).
  registration: ServiceWorkerRegistration | undefined
  subscription: PushSubscription | null
}

const deviceKey = ['notifications', 'push-device'] as const

// The app registers its service worker once the page loads, and the first visit installs it (the
// precache) before `ready` settles. Without one (the dev server, or a blocked registration) `ready`
// never settles, so this gives up: at once on the dev server, after a while otherwise.
const REGISTRATION_WAIT_MS = 30_000

function registrationWhenReady(): Promise<ServiceWorkerRegistration | undefined> {
  return new Promise((resolve) => {
    if (import.meta.env.DEV) {
      resolve(undefined)
      return
    }
    const timer = setTimeout(() => resolve(undefined), REGISTRATION_WAIT_MS)
    const settle = (registration?: ServiceWorkerRegistration) => {
      clearTimeout(timer)
      resolve(registration)
    }
    navigator.serviceWorker.ready.then(settle, () => settle())
  })
}

async function readPushDevice(): Promise<PushDevice> {
  const registration =
    (await navigator.serviceWorker.getRegistration()) ?? (await registrationWhenReady())
  const subscription = registration ? await registration.pushManager.getSubscription() : null
  return { registration, subscription }
}

interface StateInputs {
  support: PushSupport
  permission: NotificationPermission
  device: PushDevice | 'pending' | undefined
  // Whether the VAPID public key loaded.
  publicKey: boolean | 'pending'
  notify: boolean
}

function pushStateOf({ support, permission, device, publicKey, notify }: StateInputs): PushState {
  if (support !== 'supported') return support
  if (device === 'pending') return 'checking'
  if (!device?.registration) return 'unsupported'
  if (permission === 'denied') return 'denied'
  if (device.subscription && notify) return 'on'
  if (publicKey === 'pending') return 'checking'
  return publicKey ? 'off' : 'unavailable'
}

interface ProblemInputs {
  enableError: unknown
  disableFailed: boolean
  // The member closed the permission prompt without answering.
  dismissed: boolean
}

function problemOf({
  enableError,
  disableFailed,
  dismissed,
}: ProblemInputs): PushProblem | undefined {
  if (enableError instanceof ApiError && enableError.code === 'push_unavailable') {
    return 'unavailable'
  }
  if (enableError) return 'enable_failed'
  if (disableFailed) return 'disable_failed'
  return dismissed ? 'not_allowed' : undefined
}

// The push opt-in: asks for the notification permission only when the member turns it on,
// subscribes this browser with the VAPID key, registers it with the API and saves the flag;
// turning it off removes this browser's subscription and clears the flag.
export function usePushNotifications(preferences: PreferencesResponse) {
  const queryClient = useQueryClient()
  const save = useSavePreferences()
  const [support] = useState(detectPushSupport)
  const [permission, setPermission] = useState<NotificationPermission>(() =>
    support === 'supported' ? Notification.permission : 'default',
  )
  const publicKey = useQuery({
    queryKey: pushKeys.publicKey,
    queryFn: ({ signal }) => getPushPublicKey(signal),
    enabled: support === 'supported',
    staleTime: Infinity,
  })
  const device = useQuery({
    queryKey: deviceKey,
    queryFn: readPushDevice,
    enabled: support === 'supported',
    gcTime: 0,
  })

  const saveFlag = (notifyNewPromotions: boolean) =>
    save.mutateAsync({
      ...(queryClient.getQueryData<PreferencesResponse>(preferencesKeys.mine) ?? preferences),
      notifyNewPromotions,
    })

  const enable = useMutation({
    // The permission request starts in the click handler (Safari needs the user's gesture).
    mutationFn: async (permissionRequest: Promise<NotificationPermission>) => {
      const answer = await permissionRequest
      setPermission(answer)
      if (answer !== 'granted') return false
      if (!device.data?.registration || !publicKey.data) throw new Error('Push is not ready')
      // Subscribing needs the active service worker (the first visit may still be installing it).
      const registration = await navigator.serviceWorker.ready
      const subscription =
        (await registration.pushManager.getSubscription()) ??
        (await registration.pushManager.subscribe({
          userVisibleOnly: true,
          applicationServerKey: applicationServerKey(publicKey.data),
        }))
      await registerPushSubscription(subscriptionRequest(subscription))
      queryClient.setQueryData<PushDevice>(deviceKey, { registration, subscription })
      await saveFlag(true)
      return true
    },
  })

  const disable = useMutation({
    mutationFn: async () => {
      const registration = device.data?.registration
      const subscription = (await registration?.pushManager.getSubscription()) ?? null
      if (subscription) {
        await deletePushSubscription(subscription.endpoint)
        await subscription.unsubscribe()
      }
      queryClient.setQueryData<PushDevice>(deviceKey, { registration, subscription: null })
      await saveFlag(false)
    },
  })

  const state = pushStateOf({
    support,
    permission,
    device: device.isPending ? 'pending' : device.data,
    publicKey: publicKey.isPending ? 'pending' : publicKey.isSuccess,
    notify: preferences.notifyNewPromotions,
  })
  const problem = problemOf({
    enableError: enable.isError ? enable.error : undefined,
    disableFailed: disable.isError,
    dismissed: enable.data === false && permission === 'default',
  })

  const setEnabled = (on: boolean) => {
    enable.reset()
    disable.reset()
    if (on) enable.mutate(Notification.requestPermission())
    else disable.mutate()
  }

  return { state, problem, pending: enable.isPending || disable.isPending, setEnabled }
}
