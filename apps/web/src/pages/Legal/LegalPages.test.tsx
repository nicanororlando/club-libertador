import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { accountDeletedCopy } from '@/data/es-AR/account'
import { legalCopy, privacy, terms } from '@/data/es-AR/legal'
import { paths } from '@/data/paths'
import { prelaunchConfig, renderApp } from '@/test/renderApp'

describe('legal pages', () => {
  it.each([
    [paths.terms, terms],
    [paths.privacy, privacy],
  ])('renders %s as a draft with its sections', async (path, content) => {
    const { container } = renderApp(path)

    expect(await screen.findByRole('heading', { level: 1, name: content.title })).toBeVisible()
    expect(screen.getByText(legalCopy.draft)).toBeVisible()
    for (const section of content.sections) {
      expect(screen.getByRole('heading', { level: 2, name: section.heading })).toBeVisible()
    }
    expect(screen.getByText(/Última actualización: [12] de dic/)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('names the AAIP and the contact address in the privacy policy', async () => {
    renderApp(paths.privacy)

    expect(await screen.findByText(/Agencia de Acceso a la Información Pública/)).toBeVisible()
    expect(screen.getByText(/nicanororlando@gmail\.com/)).toBeVisible()
  })

  it('says what the preferences and push notifications keep, and for how long', async () => {
    renderApp(paths.privacy)

    expect(await screen.findByText(/suscripción de notificaciones/)).toBeVisible()
    expect(screen.getByText(/180 días sin uso/)).toBeVisible()
  })

  it('is available in pre-launch mode', async () => {
    renderApp(paths.terms, { config: prelaunchConfig })

    expect(await screen.findByRole('heading', { level: 1, name: terms.title })).toBeVisible()
  })
})

describe('AccountDeletedPage', () => {
  it('says goodbye and links home', async () => {
    const { container } = renderApp(paths.accountDeleted)

    expect(
      await screen.findByRole('heading', { level: 1, name: accountDeletedCopy.title }),
    ).toBeVisible()
    expect(screen.getByRole('link', { name: accountDeletedCopy.action })).toHaveAttribute(
      'href',
      '/',
    )
    expect(await axe(container)).toHaveNoViolations()
  })
})
