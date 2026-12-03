import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { server } from '@/mocks/server'

import {
  enableRemoteErrorReporting,
  reportError,
  startWebVitals,
  toClientErrorRequest,
} from './telemetry'

const { subscriptions, subscribe } = vi.hoisted(() => {
  const names: string[] = []
  return { subscriptions: names, subscribe: (name: string) => () => names.push(name) }
})

vi.mock('web-vitals', () => ({
  onCLS: subscribe('CLS'),
  onFCP: subscribe('FCP'),
  onINP: subscribe('INP'),
  onLCP: subscribe('LCP'),
  onTTFB: subscribe('TTFB'),
}))

describe('telemetry', () => {
  it('reports errors to the console', () => {
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => undefined)
    const error = new Error('boom')

    reportError(error, { route: '/' })

    expect(consoleError).toHaveBeenCalledWith(expect.any(String), error, { route: '/' })
  })

  it('subscribes to the Core Web Vitals', async () => {
    await startWebVitals(vi.fn())

    expect(subscriptions).toEqual(['CLS', 'FCP', 'INP', 'LCP', 'TTFB'])
  })
})

function captureReports() {
  const bodies: unknown[] = []
  server.use(
    http.post('/api/v1/client-errors', async ({ request }) => {
      bodies.push(await request.json())
      return new HttpResponse(null, { status: 202 })
    }),
  )
  return bodies
}

describe('client error reporting', () => {
  afterEach(() => enableRemoteErrorReporting(false))

  it('posts the error to /api/v1/client-errors once enabled', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    const bodies = captureReports()
    enableRemoteErrorReporting(true)

    reportError(new Error('boom'))

    await vi.waitFor(() => expect(bodies).toHaveLength(1))
    expect(bodies[0]).toMatchObject({ message: 'boom', path: '/', release: 'test' })
  })

  it('sends nothing while disabled (pre-launch)', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    const bodies = captureReports()

    reportError(new Error('boom'))
    await new Promise((resolve) => setTimeout(resolve, 20))

    expect(bodies).toEqual([])
  })

  it('stops after ten reports per page', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    const bodies = captureReports()
    enableRemoteErrorReporting(true)

    for (let i = 0; i < 12; i += 1) reportError(new Error(`boom ${i}`))

    await vi.waitFor(() => expect(bodies).toHaveLength(10))
  })

  it('trims fields to the API limits and drops the query and fragment', () => {
    const error = new Error('m'.repeat(600))
    error.stack = 's'.repeat(2500)

    const body = toClientErrorRequest(error, `/cuenta${'x'.repeat(300)}?code=123#frag`)

    expect(body.message).toHaveLength(500)
    expect(body.stack).toHaveLength(2000)
    expect(body.path).toHaveLength(200)
    expect(body.path).not.toContain('?')
    expect(toClientErrorRequest('plain', '/planes?plan=CUSTOMER#top')).toMatchObject({
      message: 'plain',
      stack: '',
      path: '/planes',
    })
  })
})
