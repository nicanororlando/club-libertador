import { describe, expect, it } from 'vitest'

import { isAllowedCheckoutUrl } from './useSubscription'

describe('isAllowedCheckoutUrl', () => {
  it.each([
    'https://www.mercadopago.com.ar/subscriptions/checkout?preapproval_id=pre_01',
    'https://www.mercadopago.com/subscriptions/checkout?preapproval_id=pre_01',
    'https://sandbox.mercadopago.com.ar/subscriptions/checkout?preapproval_id=pre_01',
    `${window.location.origin}/dev/checkout/pre_01`,
  ])('allows %s', (url) => {
    expect(isAllowedCheckoutUrl(url)).toBe(true)
  })

  it.each([
    'https://evil.example/pay',
    'https://www.mercadopago.com.ar.evil.example/checkout',
    'https://evil.example/www.mercadopago.com.ar',
    'https://www.mercadopago.com.ar@evil.example/checkout',
    'https://evilmercadopago.com.ar/checkout',
    'https://pagos.mercadopago.com.ar/checkout',
    'https://www.mercadopago.com.ar:8443/checkout',
    'http://www.mercadopago.com.ar/checkout',
    '//www.mercadopago.com.ar/checkout',
    '/dev/checkout/pre_01',
    'javascript:alert(1)',
    'data:text/html,pagar',
    '',
  ])('refuses %s', (url) => {
    expect(isAllowedCheckoutUrl(url)).toBe(false)
  })
})
