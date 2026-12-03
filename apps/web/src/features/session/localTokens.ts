import type { DevAuthTokenResponse } from '@/services/api-types'

// Renew the access token a minute before it expires.
export const RENEW_MARGIN_MS = 60_000

// Keeps the local identity provider's access token in memory and renews it from the session
// cookie when it's about to expire; concurrent callers share one renewal.
export class LocalTokenKeeper {
  readonly #fetchToken: () => Promise<DevAuthTokenResponse>
  readonly #now: () => number
  #token: { value: string; expiresAt: number } | undefined
  #renewing: Promise<string> | undefined

  constructor(fetchToken: () => Promise<DevAuthTokenResponse>, now: () => number = Date.now) {
    this.#fetchToken = fetchToken
    this.#now = now
  }

  get current(): string | undefined {
    return this.#token?.value
  }

  set(token: DevAuthTokenResponse): string {
    this.#token = { value: token.accessToken, expiresAt: this.#now() + token.expiresIn * 1000 }
    return token.accessToken
  }

  clear(): void {
    this.#token = undefined
  }

  // Milliseconds until the token should be renewed; undefined without a token.
  msUntilRenewal(): number | undefined {
    if (!this.#token) return undefined
    return Math.max(0, this.#token.expiresAt - RENEW_MARGIN_MS - this.#now())
  }

  async get(): Promise<string> {
    if (this.#token && (this.msUntilRenewal() ?? 0) > 0) return this.#token.value
    return this.renew()
  }

  renew(): Promise<string> {
    this.#renewing ??= this.#fetch()
    return this.#renewing
  }

  async #fetch(): Promise<string> {
    try {
      return this.set(await this.#fetchToken())
    } finally {
      this.#renewing = undefined
    }
  }
}
