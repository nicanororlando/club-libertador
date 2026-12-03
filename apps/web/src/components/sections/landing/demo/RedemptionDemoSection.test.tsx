import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { exampleCredentialWords, landing } from '@/data/es-AR/landing'
import { clock } from '@/lib/clock'
import { formatTime } from '@/lib/format'

import { RedemptionDemoSection } from './RedemptionDemoSection'
import { normalizeWords } from './useRedemptionDemo'

const copy = landing.demo
const [firstWords, secondWords] = exampleCredentialWords
const redeemedAt = Date.UTC(2026, 11, 3, 15, 30)

function phone(caption: string) {
  return within(screen.getByRole('figure', { name: caption }))
}

const memberPhone = () => phone(copy.memberPhone)
const counterPhone = () => phone(copy.counterPhone)
const wordsField = () => counterPhone().getByRole('textbox', { name: copy.counter.wordsLabel })
const button = (name: string) => counterPhone().getByRole('button', { name })

function renderDemo() {
  vi.spyOn(clock, 'now').mockReturnValue(redeemedAt)
  const user = userEvent.setup()
  const view = render(<RedemptionDemoSection />)
  return { user, ...view }
}

afterEach(() => {
  vi.restoreAllMocks()
})

describe('RedemptionDemoSection', () => {
  it('starts with an unused example credential and the counter waiting', async () => {
    const { container } = renderDemo()

    expect(screen.getByRole('heading', { level: 2, name: copy.title })).toBeVisible()
    expect(memberPhone().getByText(firstWords)).toBeVisible()
    expect(memberPhone().getByText(copy.member.hint)).toBeVisible()
    expect(button(copy.counter.scan)).toBeVisible()
    expect(wordsField()).toHaveAccessibleDescription(copy.counter.wordsHint)
    expect(screen.getByRole('status')).toBeEmptyDOMElement()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('registers the example redemption when the QR is scanned, and moves the focus to the result', async () => {
    const { user, container } = renderDemo()

    await user.click(button(copy.counter.scan))

    expect(counterPhone().getByText(copy.counter.successTitle)).toBeVisible()
    expect(counterPhone().getByText(copy.counter.member)).toBeVisible()
    expect(counterPhone().getByText(copy.counter.time(formatTime(redeemedAt)))).toBeVisible()
    expect(button(copy.counter.again)).toHaveFocus()
    expect(memberPhone().getByText(copy.member.used)).toBeVisible()
    expect(screen.getByRole('status')).toHaveTextContent(copy.status.redeemed)
    expect(counterPhone().queryByRole('textbox')).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('renews the credential with other words after a redemption', async () => {
    const { user } = renderDemo()
    await user.click(button(copy.counter.scan))

    await user.click(button(copy.counter.again))

    expect(memberPhone().getByText(secondWords)).toBeVisible()
    expect(memberPhone().queryByText(firstWords)).not.toBeInTheDocument()
    expect(memberPhone().getByText(copy.member.hint)).toBeVisible()
    expect(button(copy.counter.scan)).toHaveFocus()
    expect(screen.getByRole('status')).toHaveTextContent(copy.status.renewed)
  })

  it("accepts the credential's two words in any case, without accents and with extra spaces", async () => {
    const { user } = renderDemo()
    await user.click(button(copy.counter.scan))
    await user.click(button(copy.counter.again))
    await user.click(button(copy.counter.scan))
    await user.click(button(copy.counter.again))

    // The third example: "río claro".
    await user.type(wordsField(), '  RIO   Claro {Enter}')

    expect(counterPhone().getByText(copy.counter.successTitle)).toBeVisible()
    expect(button(copy.counter.again)).toHaveFocus()
  })

  it('refuses other words, explains where to find them and keeps the focus in the field', async () => {
    const { user, container } = renderDemo()

    await user.type(wordsField(), 'otras palabras')
    await user.click(button(copy.counter.verify))

    expect(wordsField()).toBeInvalid()
    expect(wordsField()).toHaveAccessibleDescription(copy.counter.wordsWrong)
    expect(wordsField()).toHaveFocus()
    expect(counterPhone().queryByText(copy.counter.successTitle)).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()

    await user.type(wordsField(), '!')

    expect(wordsField()).toBeValid()
    expect(wordsField()).toHaveAccessibleDescription(copy.counter.wordsHint)
  })

  it('asks for the words when the field is empty', async () => {
    const { user } = renderDemo()

    await user.click(button(copy.counter.verify))

    expect(wordsField()).toHaveAccessibleDescription(copy.counter.wordsEmpty)
    expect(wordsField()).toHaveFocus()
  })
})

describe('normalizeWords', () => {
  it.each([
    ['Río Claro', 'rio claro'],
    ['  mate\tDULCE  ', 'mate dulce'],
    ['', ''],
    ['   ', ''],
  ])('normalizes %j to %j', (typed, expected) => {
    expect(normalizeWords(typed)).toBe(expected)
  })
})
