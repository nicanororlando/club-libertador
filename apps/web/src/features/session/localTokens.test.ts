import { describe, expect, it, vi } from 'vitest'

import type { DevAuthTokenResponse } from '@/services/api-types'

import { LocalTokenKeeper, RENEW_MARGIN_MS } from './localTokens'

function setup(tokens: DevAuthTokenResponse[]) {
  let now = 1_000_000
  const fetchToken = vi.fn<() => Promise<DevAuthTokenResponse>>(async () => {
    const next = tokens.shift()
    if (!next) throw new Error('no session')
    return next
  })
  const keeper = new LocalTokenKeeper(fetchToken, () => now)
  return { keeper, fetchToken, advance: (ms: number) => (now += ms) }
}

describe('LocalTokenKeeper', () => {
  it('reuses the token until a minute before it expires, then renews it', async () => {
    const { keeper, fetchToken, advance } = setup([{ accessToken: 'second', expiresIn: 900 }])
    keeper.set({ accessToken: 'first', expiresIn: 900 })

    expect(await keeper.get()).toBe('first')
    expect(keeper.msUntilRenewal()).toBe(900_000 - RENEW_MARGIN_MS)
    advance(900_000 - RENEW_MARGIN_MS)

    expect(await keeper.get()).toBe('second')
    expect(fetchToken).toHaveBeenCalledOnce()
  })

  it('shares one renewal between concurrent callers', async () => {
    const { keeper, fetchToken } = setup([{ accessToken: 'renewed', expiresIn: 900 }])

    const tokens = await Promise.all([keeper.get(), keeper.get(), keeper.renew()])

    expect(tokens).toEqual(['renewed', 'renewed', 'renewed'])
    expect(fetchToken).toHaveBeenCalledOnce()
  })

  it('fails without a session and tries again on the next call', async () => {
    const { keeper, fetchToken } = setup([])

    await expect(keeper.get()).rejects.toThrow('no session')
    await expect(keeper.get()).rejects.toThrow('no session')
    expect(fetchToken).toHaveBeenCalledTimes(2)
    expect(keeper.current).toBeUndefined()
    expect(keeper.msUntilRenewal()).toBeUndefined()
  })

  it('forgets the token when cleared', () => {
    const { keeper } = setup([])
    keeper.set({ accessToken: 'token', expiresIn: 30 })

    expect(keeper.msUntilRenewal()).toBe(0)
    keeper.clear()

    expect(keeper.current).toBeUndefined()
  })
})
