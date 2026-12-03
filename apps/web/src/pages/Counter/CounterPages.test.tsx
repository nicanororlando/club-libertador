import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { redemptionCopy as copy } from '@/data/es-AR/redemption'
import { paths, redeemPath } from '@/data/paths'
import { mockCurrentDevice, mockRedemptionResult } from '@/mocks/data'
import { server } from '@/mocks/server'
import { renderApp } from '@/test/renderApp'

const qrPayload = 'v1.test-jti.1796223645.test-signature'
const result = copy.result
const counter = copy.counter
const pairing = copy.pairing

function apiError(status: number, code: string, detail?: Record<string, unknown>) {
  return HttpResponse.json({ errors: [{ code, description: code, detail }] }, { status })
}

// Records the bodies posted to POST /api/v1/redemptions.
function recordRedemptions(): unknown[] {
  const bodies: unknown[] = []
  server.events.on('request:start', ({ request }) => {
    if (new URL(request.url).pathname === '/api/v1/redemptions') {
      void request
        .clone()
        .json()
        .then((body: unknown) => bodies.push(body))
    }
  })
  return bodies
}

function failRedemptions(status: number, code: string, detail?: Record<string, unknown>) {
  server.use(http.post('/api/v1/redemptions', () => apiError(status, code, detail)))
}

afterEach(() => {
  window.history.replaceState(null, '', '/')
  Reflect.deleteProperty(navigator, 'vibrate')
})

describe('RedeemPage (/r/:token)', () => {
  it('shows the green screen with the member, the promotion and the time, once, and drops the token from the address bar', async () => {
    const vibrate = vi.fn<(pattern: number) => boolean>(() => true)
    Object.defineProperty(navigator, 'vibrate', { configurable: true, value: vibrate })
    const bodies = recordRedemptions()
    const { container } = renderApp(redeemPath(qrPayload), { strictMode: true })

    const heading = await screen.findByRole('heading', { level: 1, name: result.successTitle })
    await waitFor(() => expect(bodies).not.toHaveLength(0))
    expect(bodies).toEqual([{ token: qrPayload }])
    const member = mockRedemptionResult()
    expect(screen.getByText(member.memberDisplayName)).toBeVisible()
    expect(screen.getByText(member.promotionTitle)).toBeVisible()
    expect(screen.getByText(result.time('12:00:05'))).toBeVisible()
    expect(heading).toHaveFocus()
    expect(screen.getByRole('link', { name: result.done })).toHaveAttribute('href', paths.counter)
    expect(screen.queryByRole('banner')).not.toBeInTheDocument()
    expect(vibrate).toHaveBeenCalledWith(100)
    expect(window.location.pathname).toBe(paths.counter)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('tells an unpaired phone so, with no member data and a way to pair it', async () => {
    failRedemptions(401, 'device_not_paired')
    const { container } = renderApp(redeemPath(qrPayload))

    expect(
      await screen.findByRole('heading', { level: 1, name: copy.errors.device_not_paired.title }),
    ).toBeVisible()
    expect(screen.getByRole('link', { name: result.pairDevice })).toHaveAttribute(
      'href',
      paths.counterPairing,
    )
    expect(screen.getByRole('link', { name: result.back })).toHaveAttribute('href', paths.counter)
    expect(screen.queryByText(mockRedemptionResult().memberDisplayName)).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it.each([
    [422, 'credential_used'],
    [422, 'credential_expired'],
    [422, 'credential_invalid'],
    [422, 'membership_inactive'],
    [422, 'no_active_promotion'],
    [403, 'business_not_visible'],
    [409, 'ambiguous_code'],
    [429, 'device_locked'],
    [429, 'rate_limited'],
  ] as const)('shows the red screen for %i %s', async (status, code) => {
    failRedemptions(status, code)
    renderApp(redeemPath(qrPayload))

    expect(
      await screen.findByRole('heading', { level: 1, name: copy.errors[code].title }),
    ).toBeVisible()
    expect(screen.getByText(copy.errors[code].description)).toBeVisible()
    expect(screen.queryByRole('link', { name: result.pairDevice })).not.toBeInTheDocument()
  })

  it.each(['ONCE_PER_DAY', 'ONCE_PER_PROMOTION'] as const)(
    'says the member already used a promotion limited %s',
    async (limit) => {
      failRedemptions(422, 'redemption_limit_reached', { limit })
      const { container } = renderApp(redeemPath(qrPayload))

      expect(
        await screen.findByRole('heading', { level: 1, name: copy.limitReached[limit].title }),
      ).toBeVisible()
      expect(await axe(container)).toHaveNoViolations()
    },
  )

  it('explains a lost connection and an unexpected failure', async () => {
    server.use(http.post('/api/v1/redemptions', () => HttpResponse.error()))
    const { unmount } = renderApp(redeemPath(qrPayload))
    expect(
      await screen.findByRole('heading', { level: 1, name: copy.errors.network_error.title }),
    ).toBeVisible()
    unmount()

    failRedemptions(500, 'server_error')
    renderApp(redeemPath('v1.other'))
    expect(
      await screen.findByRole('heading', { level: 1, name: copy.errors.default.title }),
    ).toBeVisible()
  })
})

async function renderCounter() {
  const view = renderApp(paths.counter)
  await screen.findByRole('heading', { level: 1, name: mockCurrentDevice.businessName })
  return view
}

describe('CounterPage (/mostrador)', () => {
  it('shows the business, the promotion, how to scan and the two-word form', async () => {
    const { container } = await renderCounter()

    expect(screen.getByText(counter.device(mockCurrentDevice.deviceName))).toBeVisible()
    expect(screen.getByText(mockCurrentDevice.promotion!.title)).toBeVisible()
    expect(screen.getByRole('heading', { name: counter.scanTitle })).toBeVisible()
    expect(screen.getByRole('textbox', { name: counter.firstWord })).toHaveAttribute(
      'autocomplete',
      'off',
    )
    expect(screen.queryByRole('banner')).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('warns when the business has no active promotion', async () => {
    server.use(
      http.get('/api/v1/devices/me', () =>
        HttpResponse.json({ content: { ...mockCurrentDevice, promotion: null }, metadata: {} }),
      ),
    )
    await renderCounter()

    expect(screen.getByText(counter.noPromotion)).toBeVisible()
  })

  it('sends an unpaired phone to pairing', async () => {
    server.use(http.get('/api/v1/devices/me', () => apiError(401, 'device_not_paired')))
    const { router } = renderApp(paths.counter)

    expect(await screen.findByRole('heading', { level: 1, name: pairing.title })).toBeVisible()
    expect(router.state.location.pathname).toBe(paths.counterPairing)
  })

  it('explains a business that members cannot see', async () => {
    server.use(http.get('/api/v1/devices/me', () => apiError(403, 'business_not_visible')))
    renderApp(paths.counter)

    expect(await screen.findByRole('alert')).toHaveTextContent(counter.notVisible.title)
  })

  it('redeems the two words and goes back to the form after the green screen', async () => {
    const bodies = recordRedemptions()
    await renderCounter()

    await userEvent.type(screen.getByRole('textbox', { name: counter.firstWord }), ' Manzana ')
    await userEvent.type(screen.getByRole('textbox', { name: counter.secondWord }), 'DORADA')
    await userEvent.click(screen.getByRole('button', { name: counter.verify }))

    expect(
      await screen.findByRole('heading', { level: 1, name: result.successTitle }),
    ).toBeVisible()
    await waitFor(() => expect(bodies).toEqual([{ words: ['manzana', 'dorada'] }]))
    await userEvent.click(screen.getByRole('button', { name: result.done }))

    expect(await screen.findByRole('textbox', { name: counter.firstWord })).toHaveValue('')
  })

  it('asks for both words before verifying', async () => {
    const bodies = recordRedemptions()
    const { container } = await renderCounter()

    await userEvent.type(screen.getByRole('textbox', { name: counter.firstWord }), 'manzana')
    await userEvent.click(screen.getByRole('button', { name: counter.verify }))

    expect(screen.getByText(counter.wordsInvalid)).toBeVisible()
    expect(bodies).toEqual([])
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows the red screen for wrong words and the lockout', async () => {
    failRedemptions(429, 'device_locked')
    await renderCounter()

    await userEvent.type(screen.getByRole('textbox', { name: counter.firstWord }), 'tren')
    await userEvent.type(screen.getByRole('textbox', { name: counter.secondWord }), 'veloz')
    await userEvent.click(screen.getByRole('button', { name: counter.verify }))

    expect(
      await screen.findByRole('heading', { level: 1, name: copy.errors.device_locked.title }),
    ).toBeVisible()
    await userEvent.click(screen.getByRole('button', { name: result.back }))
    expect(await screen.findByRole('button', { name: counter.verify })).toBeVisible()
  })

  it('unpairs this phone after confirming', async () => {
    let unpaired = false
    server.use(
      http.delete('/api/v1/devices/me', () => {
        unpaired = true
        return new HttpResponse(null, { status: 204 })
      }),
    )
    const { router } = await renderCounter()

    await userEvent.click(screen.getByRole('button', { name: counter.unpair }))
    const dialog = screen.getByRole('dialog', { name: counter.unpairDialog.title })
    await userEvent.click(
      within(dialog).getByRole('button', { name: counter.unpairDialog.confirm }),
    )

    await waitFor(() => expect(router.state.location.pathname).toBe(paths.counterPairing))
    expect(unpaired).toBe(true)
  })
})

async function fillPairing(code: string, name: string) {
  await userEvent.type(screen.getByRole('textbox', { name: pairing.code }), code)
  await userEvent.type(screen.getByRole('textbox', { name: pairing.name }), name)
  await userEvent.click(screen.getByRole('button', { name: pairing.submit }))
}

describe('CounterPairingPage (/mostrador/vincular)', () => {
  it('pairs this phone and opens the counter with a confirmation', async () => {
    const bodies: unknown[] = []
    server.use(
      http.post('/api/v1/devices', async ({ request }) => {
        bodies.push(await request.json())
        return HttpResponse.json(
          { content: { deviceId: 'dev_03', businessName: mockCurrentDevice.businessName } },
          { status: 201 },
        )
      }),
    )
    const { container, router } = renderApp(paths.counterPairing)
    await screen.findByRole('heading', { level: 1, name: pairing.title })
    expect(await axe(container)).toHaveNoViolations()

    await fillPairing('k7qm-2xrd', ' Caja 2 ')

    expect(await screen.findByText(pairing.done(mockCurrentDevice.businessName))).toBeVisible()
    expect(router.state.location.pathname).toBe(paths.counter)
    expect(bodies).toEqual([{ code: 'K7QM-2XRD', name: 'Caja 2' }])
  })

  it('checks the code and the name first', async () => {
    const { container } = renderApp(paths.counterPairing)
    await screen.findByRole('heading', { level: 1, name: pairing.title })

    await fillPairing('K7QM', 'C')

    expect(screen.getByText(pairing.codeInvalid)).toBeVisible()
    expect(screen.getByText(pairing.nameInvalid)).toBeVisible()
    expect(screen.getByRole('textbox', { name: pairing.code })).toHaveFocus()
    expect(await axe(container)).toHaveNoViolations()
  })

  it.each([
    [404, 'invalid_pairing_code'],
    [409, 'device_limit_reached'],
    [409, 'business_suspended'],
    [429, 'rate_limited'],
  ] as const)('explains a %i %s', async (status, code) => {
    server.use(http.post('/api/v1/devices', () => apiError(status, code)))
    renderApp(paths.counterPairing)
    await screen.findByRole('heading', { level: 1, name: pairing.title })

    await fillPairing('K7QM2XRD', 'Caja 2')

    expect(await screen.findByRole('alert')).toHaveTextContent(pairing.errors[code])
  })
})
