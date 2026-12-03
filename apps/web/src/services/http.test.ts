import { http as mswHttp, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { server } from '@/mocks/server'

import {
  ApiError,
  apiDownload,
  apiRequest,
  fetchJson,
  onUnauthorized,
  setAccessTokenProvider,
  uploadForm,
} from './http'

describe('apiRequest', () => {
  let removeHandler: (() => void) | undefined
  afterEach(() => removeHandler?.())

  it('returns the content and metadata of the success envelope', async () => {
    let accept: string | null = null
    server.use(
      mswHttp.get('/api/planes', ({ request }) => {
        accept = request.headers.get('Accept')
        return HttpResponse.json({ content: [{ id: 'basico' }], metadata: { contentItemCount: 1 } })
      }),
    )

    const response = await apiRequest<{ id: string }[]>('/api/planes')

    expect(response.content).toEqual([{ id: 'basico' }])
    expect(response.metadata).toEqual({ contentItemCount: 1 })
    expect(accept).toBe('application/json')
  })

  it('sends a JSON body', async () => {
    let received: unknown
    server.use(
      mswHttp.post('/api/socios', async ({ request }) => {
        received = await request.json()
        return HttpResponse.json({ content: { id: '1' }, metadata: {} }, { status: 201 })
      }),
    )

    await apiRequest('/api/socios', { method: 'POST', body: { nombre: 'Ana' } })

    expect(received).toEqual({ nombre: 'Ana' })
  })

  it('returns no content for 204 responses', async () => {
    server.use(mswHttp.delete('/api/socios/1', () => new HttpResponse(null, { status: 204 })))

    const response = await apiRequest('/api/socios/1', { method: 'DELETE' })

    expect(response.content).toBeUndefined()
  })

  it('returns no content for a 202 without a body', async () => {
    server.use(mswHttp.post('/api/socios/1/email', () => new HttpResponse(null, { status: 202 })))

    const response = await apiRequest('/api/socios/1/email', { method: 'POST' })

    expect(response.content).toBeUndefined()
  })

  it('turns the error envelope of a 4xx into an ApiError with status and code', async () => {
    server.use(
      mswHttp.get('/api/planes', () =>
        HttpResponse.json(
          { errors: [{ code: 'invalid_field', description: 'limit is too big', field: 'limit' }] },
          { status: 400 },
        ),
      ),
    )

    const request = apiRequest('/api/planes')

    await expect(request).rejects.toBeInstanceOf(ApiError)
    await expect(request).rejects.toMatchObject({
      status: 400,
      code: 'invalid_field',
      errors: [expect.objectContaining({ field: 'limit' })],
    })
  })

  it('reports a 5xx without an envelope as server_error', async () => {
    server.use(mswHttp.get('/api/planes', () => new HttpResponse('Bad gateway', { status: 502 })))

    await expect(apiRequest('/api/planes')).rejects.toMatchObject({
      status: 502,
      code: 'server_error',
    })
  })

  it('reports a network failure as network_error', async () => {
    server.use(mswHttp.get('/api/planes', () => HttpResponse.error()))

    await expect(apiRequest('/api/planes')).rejects.toMatchObject({
      status: 0,
      code: 'network_error',
    })
  })

  it('reports a successful response with a non-JSON body as invalid_response', async () => {
    server.use(mswHttp.get('/api/planes', () => HttpResponse.text('<html></html>')))

    await expect(apiRequest('/api/planes')).rejects.toMatchObject({
      status: 200,
      code: 'invalid_response',
    })
  })

  it('lets a call skip fresh browser-cached responses', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch')
    server.use(
      mswHttp.get('/api/categorias', () => HttpResponse.json({ content: [], metadata: {} })),
    )

    await apiRequest('/api/categorias')
    await apiRequest('/api/categorias', { cache: 'no-cache' })

    expect(fetchSpy.mock.calls.map(([, init]) => init?.cache)).toEqual([undefined, 'no-cache'])
  })

  it('rejects absolute URLs', async () => {
    await expect(apiRequest('https://example.com/api/planes')).rejects.toThrow(TypeError)
    await expect(apiRequest('//example.com/api/planes')).rejects.toThrow(TypeError)
  })

  it.each(['/\t/example.com/api/v1/planes', '/\\example.com/api/v1/planes'])(
    'never sends the token to a path that resolves to another origin (%j)',
    async (path) => {
      const fetchSpy = vi.spyOn(globalThis, 'fetch')
      const removeProvider = setAccessTokenProvider(() => Promise.resolve('token'))

      await expect(apiRequest(path)).rejects.toThrow(TypeError)

      expect(fetchSpy).not.toHaveBeenCalled()
      removeProvider()
    },
  )

  it('calls the unauthorized hook on a bearer 401 and keeps rejecting', async () => {
    const handler = vi.fn<() => void>()
    removeHandler = onUnauthorized(handler)
    const removeProvider = setAccessTokenProvider(() => Promise.resolve('token'))
    server.use(
      mswHttp.get('/api/me', () =>
        HttpResponse.json(
          { errors: [{ code: 'unauthorized', description: 'Sign in' }] },
          { status: 401 },
        ),
      ),
    )

    await expect(apiRequest('/api/me', { auth: 'bearer' })).rejects.toMatchObject({ status: 401 })
    expect(handler).toHaveBeenCalledOnce()
    removeProvider()
  })
})

function captureAuthorization(path: string) {
  const seen: (string | null)[] = []
  server.use(
    mswHttp.get(path, ({ request }) => {
      seen.push(request.headers.get('Authorization'))
      return HttpResponse.json({ content: {}, metadata: {} })
    }),
  )
  return seen
}

function answer401(path: string) {
  server.use(
    mswHttp.get(path, () =>
      HttpResponse.json(
        { errors: [{ code: 'unauthorized', description: 'Sign in' }] },
        { status: 401 },
      ),
    ),
  )
}

describe('auth modes', () => {
  const cleanups: (() => void)[] = []
  afterEach(() => {
    for (const cleanup of cleanups.splice(0)) cleanup()
  })

  it('sends the access token on /api/v1 calls by default (bearer)', async () => {
    cleanups.push(setAccessTokenProvider(() => Promise.resolve('token-1')))
    const seen = captureAuthorization('/api/v1/users/me')

    await apiRequest('/api/v1/users/me')

    expect(seen).toEqual(['Bearer token-1'])
  })

  it('sends no token in device and none modes', async () => {
    const provider = vi.fn<() => Promise<string>>(() => Promise.resolve('token-1'))
    cleanups.push(setAccessTokenProvider(provider))
    const seen = captureAuthorization('/api/v1/plans')

    await apiRequest('/api/v1/plans', { auth: 'none' })
    await apiRequest('/api/v1/plans', { auth: 'device' })

    expect(seen).toEqual([null, null])
    expect(provider).not.toHaveBeenCalled()
  })

  it('asks to sign in again on a bearer 401', async () => {
    const handler = vi.fn<(reason: string) => void>()
    cleanups.push(
      onUnauthorized(handler),
      setAccessTokenProvider(() => Promise.resolve('t')),
    )
    answer401('/api/v1/users/me')

    await expect(apiRequest('/api/v1/users/me')).rejects.toMatchObject({ status: 401 })
    expect(handler).toHaveBeenCalledExactlyOnceWith('unauthorized')
  })

  it.each(['device', 'none'] as const)('returns a %s 401 to the caller only', async (auth) => {
    const handler = vi.fn<(reason: string) => void>()
    cleanups.push(onUnauthorized(handler))
    answer401('/api/v1/devices/me')

    await expect(apiRequest('/api/v1/devices/me', { auth })).rejects.toMatchObject({
      status: 401,
      code: 'unauthorized',
    })
    expect(handler).not.toHaveBeenCalled()
  })

  it('asks to sign in again when a bearer call needs MFA', async () => {
    const handler = vi.fn<(reason: string) => void>()
    cleanups.push(
      onUnauthorized(handler),
      setAccessTokenProvider(() => Promise.resolve('t')),
    )
    server.use(
      mswHttp.get('/api/v1/admin/members', () =>
        HttpResponse.json(
          { errors: [{ code: 'mfa_required', description: 'MFA' }] },
          { status: 403 },
        ),
      ),
    )

    await expect(apiRequest('/api/v1/admin/members')).rejects.toMatchObject({ status: 403 })
    expect(handler).toHaveBeenCalledExactlyOnceWith('mfa_required')
  })

  it('reports a bearer 401 for a deleted account apart, so the session ends', async () => {
    const handler = vi.fn<(reason: string) => void>()
    cleanups.push(
      onUnauthorized(handler),
      setAccessTokenProvider(() => Promise.resolve('t')),
    )
    server.use(
      mswHttp.get('/api/v1/users/me', () =>
        HttpResponse.json(
          { errors: [{ code: 'account_deleted', description: 'Deleted' }] },
          { status: 401 },
        ),
      ),
    )

    await expect(apiRequest('/api/v1/users/me')).rejects.toMatchObject({
      status: 401,
      code: 'account_deleted',
    })
    expect(handler).toHaveBeenCalledExactlyOnceWith('account_deleted')
  })

  it('treats a bearer call without a token as unauthorized, without calling the API', async () => {
    const handler = vi.fn<(reason: string) => void>()
    cleanups.push(
      onUnauthorized(handler),
      setAccessTokenProvider(() => Promise.reject(new Error('login_required'))),
    )
    const seen = captureAuthorization('/api/v1/users/me')

    await expect(apiRequest('/api/v1/users/me')).rejects.toMatchObject({ status: 401 })
    expect(handler).toHaveBeenCalledExactlyOnceWith('unauthorized')
    expect(seen).toEqual([])
  })
})

describe('apiDownload', () => {
  it('returns the file and its name from Content-Disposition', async () => {
    server.use(
      mswHttp.get(
        '/api/export',
        () =>
          new HttpResponse('{"a":1}', {
            headers: {
              'Content-Type': 'application/json',
              'Content-Disposition': 'attachment; filename="datos.json"',
            },
          }),
      ),
    )

    const file = await apiDownload('/api/export', { auth: 'none' })

    expect(file.filename).toBe('datos.json')
    expect(await file.blob.text()).toBe('{"a":1}')
  })
})

describe('fetchJson', () => {
  it('returns the raw JSON body', async () => {
    server.use(mswHttp.get('/settings.json', () => HttpResponse.json({ value: 1 })))

    await expect(fetchJson('/settings.json')).resolves.toEqual({ value: 1 })
  })
})

describe('uploadForm', () => {
  let cleanup: (() => void)[] = []
  afterEach(() => {
    for (const remove of cleanup) remove()
    cleanup = []
  })

  it('answers the error envelope of a failed upload and signals a bearer 401', async () => {
    const handler = vi.fn<(reason: string) => void>()
    cleanup.push(
      onUnauthorized(handler),
      setAccessTokenProvider(() => Promise.resolve('token')),
    )
    server.use(
      mswHttp.post('/api/dev/media/upload', () =>
        HttpResponse.json(
          { errors: [{ code: 'unauthorized', description: 'x' }] },
          { status: 401 },
        ),
      ),
    )

    await expect(
      uploadForm('/api/dev/media/upload', new FormData(), { auth: 'bearer' }),
    ).rejects.toMatchObject({ status: 401, code: 'unauthorized' })
    expect(handler).toHaveBeenCalledExactlyOnceWith('unauthorized')
  })

  it('reports a network failure', async () => {
    server.use(mswHttp.post('/api/dev/media/upload', () => HttpResponse.error()))

    await expect(uploadForm('/api/dev/media/upload', new FormData())).rejects.toMatchObject({
      status: 0,
      code: 'network_error',
    })
  })

  it('refuses plain http and protocol-relative URLs', async () => {
    for (const url of ['http://example.com/upload', '//example.com/upload']) {
      await expect(uploadForm(url, new FormData())).rejects.toBeInstanceOf(TypeError)
    }
  })

  it('treats a path that resolves to another origin as cross-origin: no token', async () => {
    const provider = vi.fn<() => Promise<string>>(() => Promise.resolve('token'))
    cleanup.push(setAccessTokenProvider(provider))

    await expect(
      uploadForm('/\t/example.com/upload', new FormData(), { auth: 'bearer' }),
    ).rejects.toBeInstanceOf(TypeError)
    expect(provider).not.toHaveBeenCalled()
  })

  it('stops when the caller aborts', async () => {
    const controller = new AbortController()
    controller.abort()

    await expect(
      uploadForm('/api/dev/media/upload', new FormData(), { signal: controller.signal }),
    ).rejects.toMatchObject({ name: 'AbortError' })
  })
})
