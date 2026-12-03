import { sameOriginPath } from '@/lib/sameOrigin'

export interface ApiErrorItem {
  code: string
  description: string
  field?: string
  detail?: Record<string, unknown>
}

export interface ApiMetadata {
  contentItemCount?: number
  pagination?: { offset: number; limit: number; total: number }
  [key: string]: unknown
}

export interface ApiResponse<T> {
  content: T
  metadata: ApiMetadata
}

export class ApiError extends Error {
  readonly status: number
  readonly code: string
  readonly errors: ApiErrorItem[]

  constructor({ status, code, errors }: { status: number; code: string; errors: ApiErrorItem[] }) {
    super(`Request failed with status ${status} (${code})`)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.errors = errors
  }
}

// How a call authenticates: `bearer` sends the member's access token (default for /api/v1/**),
// `device` relies on the paired-device cookie only, `none` is for anonymous routes.
export type AuthMode = 'bearer' | 'device' | 'none'

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  body?: unknown
  signal?: AbortSignal
  auth?: AuthMode
  // The browser cache mode; `no-cache` revalidates a response the API lets the browser cache.
  cache?: RequestCache
}

// Why the session must end: no valid token or an admin route that needs MFA (sign in again), or
// the member deleted the account (sign out).
export type UnauthorizedReason = 'unauthorized' | 'mfa_required' | 'account_deleted'

type AccessTokenProvider = () => Promise<string>

let unauthorizedHandler: ((reason: UnauthorizedReason) => void) | undefined
let accessTokenProvider: AccessTokenProvider | undefined

// Lets the session layer react to a bearer 401 or 403 mfa_required (sign in again).
// Returns a function that removes it.
export function onUnauthorized(handler: (reason: UnauthorizedReason) => void): () => void {
  unauthorizedHandler = handler
  return () => {
    if (unauthorizedHandler === handler) unauthorizedHandler = undefined
  }
}

// Lets the session layer supply access tokens for bearer calls. Returns a function that removes it.
export function setAccessTokenProvider(provider: AccessTokenProvider): () => void {
  accessTokenProvider = provider
  return () => {
    if (accessTokenProvider === provider) accessTokenProvider = undefined
  }
}

function defaultAuthMode(path: string): AuthMode {
  return path.startsWith('/api/v1/') ? 'bearer' : 'none'
}

function unauthorized(): ApiError {
  return new ApiError({ status: 401, code: 'unauthorized', errors: [] })
}

async function authorizationHeader(auth: AuthMode): Promise<Record<string, string>> {
  if (auth !== 'bearer') return {}
  if (!accessTokenProvider) {
    unauthorizedHandler?.('unauthorized')
    throw unauthorized()
  }
  try {
    return { Authorization: `Bearer ${await accessTokenProvider()}` }
  } catch {
    unauthorizedHandler?.('unauthorized')
    throw unauthorized()
  }
}

// The only place in the app that calls fetch. URLs are always relative (same origin), checked by
// parsing: the request goes to the path the browser resolves, never to another origin.
async function send(path: string, { method = 'GET', body, signal, auth, cache }: RequestOptions) {
  const url = sameOriginPath(path, window.location.origin)
  if (url === undefined) {
    throw new TypeError(`Expected a relative URL, received "${path}"`)
  }
  const headers: Record<string, string> = {
    Accept: 'application/json',
    ...(await authorizationHeader(auth ?? defaultAuthMode(path))),
  }
  if (body !== undefined) headers['Content-Type'] = 'application/json'

  try {
    return await fetch(url, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
      credentials: 'same-origin',
      cache,
      signal,
    })
  } catch (error) {
    if (signal?.aborted) throw error
    throw new ApiError({ status: 0, code: 'network_error', errors: [] })
  }
}

async function readJson(response: Response): Promise<unknown> {
  try {
    return await response.json()
  } catch {
    return undefined
  }
}

function isErrorEnvelope(body: unknown): body is { errors: ApiErrorItem[] } {
  return (
    typeof body === 'object' &&
    body !== null &&
    Array.isArray((body as { errors?: unknown }).errors) &&
    (body as { errors: unknown[] }).errors.length > 0
  )
}

function errorFrom(status: number, body: unknown): ApiError {
  if (isErrorEnvelope(body)) {
    const [first] = body.errors
    return new ApiError({ status, code: first?.code ?? 'unknown_error', errors: body.errors })
  }
  const code = status >= 500 ? 'server_error' : 'unknown_error'
  return new ApiError({ status, code, errors: [] })
}

async function toApiError(response: Response): Promise<ApiError> {
  return errorFrom(response.status, await readJson(response))
}

async function parseSuccess(response: Response): Promise<unknown> {
  // 204 and bodiless 202 Accepted (for example a queued deletion) carry no content.
  const text = await response.text()
  if (text === '') return undefined
  try {
    return JSON.parse(text) as unknown
  } catch {
    throw new ApiError({ status: response.status, code: 'invalid_response', errors: [] })
  }
}

// Only bearer calls send the member to sign in again; device and anonymous calls get the error.
function signalUnauthorized(error: ApiError, auth: AuthMode) {
  if (auth !== 'bearer') return
  if (error.status === 401) {
    unauthorizedHandler?.(error.code === 'account_deleted' ? 'account_deleted' : 'unauthorized')
  } else if (error.status === 403 && error.code === 'mfa_required')
    unauthorizedHandler?.('mfa_required')
}

async function sendChecked(path: string, options: RequestOptions): Promise<Response> {
  const response = await send(path, options)
  if (!response.ok) {
    const error = await toApiError(response)
    signalUnauthorized(error, options.auth ?? defaultAuthMode(path))
    throw error
  }
  return response
}

async function sendAndParse(path: string, options: RequestOptions): Promise<unknown> {
  return parseSuccess(await sendChecked(path, options))
}

// Calls an API route that answers with the standard envelope.
export async function apiRequest<T>(
  path: string,
  options: RequestOptions = {},
): Promise<ApiResponse<T>> {
  const body = (await sendAndParse(path, options)) as Partial<ApiResponse<T>> | undefined
  return { content: body?.content as T, metadata: body?.metadata ?? {} }
}

// Fetches a same-origin JSON document that has no envelope (for example /config.json).
export async function fetchJson<T>(path: string, options: RequestOptions = {}): Promise<T> {
  return (await sendAndParse(path, options)) as T
}

export interface DownloadedFile {
  blob: Blob
  filename: string | undefined
}

function filenameFrom(contentDisposition: string | null): string | undefined {
  const match = contentDisposition?.match(/filename="?([^";]+)"?/i)
  return match?.[1]
}

// Fetches a file the API serves as an attachment (for example the personal data export).
export async function apiDownload(
  path: string,
  options: RequestOptions = {},
): Promise<DownloadedFile> {
  const response = await sendChecked(path, options)
  return {
    blob: await response.blob(),
    filename: filenameFrom(response.headers.get('Content-Disposition')),
  }
}

export interface UploadOptions {
  // Only a same-origin upload can send the member's token; a cross-origin one never does.
  auth?: AuthMode
  signal?: AbortSignal
  // The fraction of the file sent so far (0 to 1).
  onProgress?: (fraction: number) => void
}

// Uploads can be large on a slow mobile connection, but never hang forever.
export const UPLOAD_TIMEOUT_MS = 120_000

interface RawResponse {
  status: number
  text: string
}

// An absolute https URL (parsed without a base, so "//host" and paths never qualify).
function isHttpsUrl(url: string): boolean {
  return URL.canParse(url) && new URL(url).protocol === 'https:'
}

function parseText(text: string): unknown {
  try {
    return text === '' ? undefined : (JSON.parse(text) as unknown)
  } catch {
    return undefined
  }
}

// XMLHttpRequest, because fetch can't report upload progress.
function postWithProgress(
  url: string,
  form: FormData,
  headers: Record<string, string>,
  { signal, onProgress }: UploadOptions,
): Promise<RawResponse> {
  return new Promise((resolve, reject) => {
    const request = new XMLHttpRequest()
    const networkError = () =>
      reject(new ApiError({ status: 0, code: 'network_error', errors: [] }))
    request.open('POST', url)
    request.timeout = UPLOAD_TIMEOUT_MS
    for (const [name, value] of Object.entries({ Accept: 'application/json', ...headers })) {
      request.setRequestHeader(name, value)
    }
    request.upload.addEventListener('progress', (event) => {
      if (event.lengthComputable && event.total > 0) onProgress?.(event.loaded / event.total)
    })
    request.addEventListener('load', () =>
      resolve({ status: request.status, text: request.responseText }),
    )
    request.addEventListener('error', networkError)
    request.addEventListener('timeout', networkError)
    request.addEventListener('abort', () =>
      reject(new DOMException('Upload aborted', 'AbortError')),
    )
    signal?.addEventListener('abort', () => request.abort(), { once: true })
    request.send(form)
  })
}

// Posts a multipart form with upload progress: a same-origin path, or an https URL the caller
// has checked (for example the image storage of an upload ticket). Answers the parsed JSON body.
export async function uploadForm(
  url: string,
  form: FormData,
  options: UploadOptions = {},
): Promise<unknown> {
  const path = sameOriginPath(url, window.location.origin)
  if (path === undefined && !isHttpsUrl(url)) {
    throw new TypeError(`Expected a relative or https URL, received "${url}"`)
  }
  options.signal?.throwIfAborted()
  const auth = path === undefined ? 'none' : (options.auth ?? 'none')
  const { status, text } = await postWithProgress(
    path ?? url,
    form,
    await authorizationHeader(auth),
    options,
  )
  const body = parseText(text)
  if (status >= 200 && status < 300) return body
  const error = errorFrom(status, body)
  signalUnauthorized(error, auth)
  throw error
}
