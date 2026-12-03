import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { landing } from '@/data/es-AR/landing'

import { CategoriesSection } from './CategoriesSection'
import { FaqSection } from './FaqSection'

const copy = landing.categories
const [first, second] = copy.examples

const chip = (name: string) =>
  within(screen.getByRole('group', { name: copy.legend })).getByRole('button', { name })

describe('CategoriesSection', () => {
  it('offers every category and shows an example promotion of the first one', async () => {
    const { container } = render(<CategoriesSection />)

    const chips = within(screen.getByRole('group', { name: copy.legend })).getAllByRole('button')
    expect(chips.map((button) => button.textContent)).toEqual(copy.items)
    expect(chip(first.category)).toHaveAttribute('aria-pressed', 'true')
    const example = within(screen.getByRole('article'))
    expect(example.getByRole('heading', { level: 3, name: first.benefit })).toBeVisible()
    expect(example.getByText(copy.example)).toBeVisible()
    expect(screen.getByText(copy.disclaimer)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows the example of the category the visitor chooses', async () => {
    const user = userEvent.setup()
    const { container } = render(<CategoriesSection />)

    await user.click(chip(second.category))

    expect(chip(second.category)).toHaveAttribute('aria-pressed', 'true')
    expect(chip(first.category)).toHaveAttribute('aria-pressed', 'false')
    const example = within(screen.getByRole('article'))
    expect(example.getByRole('heading', { level: 3, name: second.benefit })).toBeVisible()
    expect(example.getByText(second.category)).toBeVisible()
    expect(screen.queryByRole('heading', { name: first.benefit })).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })
})

describe('FaqSection', () => {
  it('lists every question closed, with its answer inside', async () => {
    const { container } = render(<FaqSection />)

    expect(screen.getByRole('heading', { level: 2, name: landing.faq.title })).toBeVisible()
    for (const item of landing.faq.items) {
      const details = screen.getByText(item.question).closest('details')
      expect(details).not.toHaveAttribute('open')
      expect(details).toHaveTextContent(item.answer)
    }
    expect(await axe(container)).toHaveNoViolations()
  })
})
