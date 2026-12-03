import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { uiLabels } from '@/data/es-AR/uiLabels'
import { simulateUpdateAvailable, updateServiceWorker } from '@/test/pwaRegisterStub'

import { UpdateToast } from './UpdateToast'

const copy = uiLabels.serviceWorkerUpdate

describe('UpdateToast', () => {
  it('stays empty until a new version is available', () => {
    render(<UpdateToast />)

    expect(screen.getByRole('status')).toBeEmptyDOMElement()
  })

  it('offers the new version and activates it on "Actualizar"', async () => {
    const { container } = render(<UpdateToast />)

    act(() => simulateUpdateAvailable())

    expect(screen.getByRole('status')).toHaveTextContent(copy.message)
    expect(await axe(container)).toHaveNoViolations()
    await userEvent.click(screen.getByRole('button', { name: copy.update }))
    expect(updateServiceWorker).toHaveBeenCalledWith(true)
  })

  it('hides the prompt on "Ahora no"', async () => {
    render(<UpdateToast />)
    act(() => simulateUpdateAvailable())

    await userEvent.click(screen.getByRole('button', { name: copy.dismiss }))

    expect(screen.getByRole('status')).toBeEmptyDOMElement()
    expect(updateServiceWorker).not.toHaveBeenCalled()
  })
})
