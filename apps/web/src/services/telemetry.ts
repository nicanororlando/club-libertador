import type { Metric } from 'web-vitals'

import type { ClientErrorRequest } from './api-types'
import { apiRequest } from './http'

// Limits from the client-errors route (spec 07 api-spec.md).
const limits = { message: 500, stack: 2000, path: 200, release: 40 } as const
const maxReportsPerPage = 10

let remoteReporting = false
let sentReports = 0

// Remote reporting is off until the app knows it may call /api (never in pre-launch mode).
export function enableRemoteErrorReporting(enabled: boolean): void {
  remoteReporting = enabled
  sentReports = 0
}

export function toClientErrorRequest(error: unknown, pathname: string): ClientErrorRequest {
  const message = error instanceof Error ? error.message : String(error)
  const stack = error instanceof Error ? (error.stack ?? '') : ''
  return {
    message: message.slice(0, limits.message),
    stack: stack.slice(0, limits.stack),
    // Query strings and fragments may hold personal data or codes; only the path is sent.
    path: pathname.split(/[?#]/)[0]?.slice(0, limits.path) ?? '',
    release: APP_RELEASE.slice(0, limits.release),
  }
}

async function postClientError(body: ClientErrorRequest): Promise<void> {
  try {
    await apiRequest('/api/v1/client-errors', { method: 'POST', body, auth: 'none' })
  } catch {
    // The error is already in the console; reporting the failed report could loop.
  }
}

export function reportError(error: unknown, context?: Record<string, unknown>): void {
  console.error('[club-libertador] unexpected error', error, context ?? {})
  if (!remoteReporting || sentReports >= maxReportsPerPage) return
  sentReports += 1
  void postClientError(toClientErrorRequest(error, window.location.pathname))
}

export function reportMetric(metric: Metric): void {
  if (import.meta.env.DEV) console.info(`[web-vitals] ${metric.name}`, metric.value, metric.rating)
}

export async function startWebVitals(report: (metric: Metric) => void = reportMetric) {
  const { onCLS, onFCP, onINP, onLCP, onTTFB } = await import('web-vitals')
  for (const subscribe of [onCLS, onFCP, onINP, onLCP, onTTFB]) subscribe(report)
}
