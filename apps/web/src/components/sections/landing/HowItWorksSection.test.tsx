import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { welcomeCopy } from '@/data/es-AR/welcome'

import { HowItWorksSection } from './HowItWorksSection'

const tour = welcomeCopy.tour
const audience = tour.audience
const memberTitles = [
  tour.plan.title,
  tour.discover.title,
  tour.credential.title,
  tour.confirmation.title,
]
const businessTitles = [
  tour.business.join.title,
  tour.business.publish.title,
  tour.business.scan.title,
  tour.business.results.title,
]

const option = (name: string) =>
  within(screen.getByRole('group', { name: audience.label })).getByRole('button', { name })

// The step headings of the carousel, in order.
const stepTitles = () =>
  screen.getAllByRole('heading', { level: 3 }).map((heading) => heading.textContent)

const currentMarker = () =>
  within(screen.getByRole('navigation', { name: tour.markersLabel }))
    .getAllByRole('button')
    .findIndex((button) => button.getAttribute('aria-current') === 'step')

describe('HowItWorksSection', () => {
  it('shows how members use the club by default', async () => {
    const { container } = render(<HowItWorksSection />)

    expect(option(audience.members)).toHaveAttribute('aria-pressed', 'true')
    expect(option(audience.businesses)).toHaveAttribute('aria-pressed', 'false')
    expect(stepTitles()).toEqual(memberTitles)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('switches to the business steps from the first one, and back', async () => {
    const user = userEvent.setup()
    const { container } = render(<HowItWorksSection />)

    await user.click(within(screen.getByRole('navigation')).getAllByRole('button')[2]!)
    expect(currentMarker()).toBe(2)

    await user.click(option(audience.businesses))

    expect(option(audience.businesses)).toHaveAttribute('aria-pressed', 'true')
    expect(option(audience.members)).toHaveAttribute('aria-pressed', 'false')
    expect(stepTitles()).toEqual(businessTitles)
    expect(currentMarker()).toBe(0)
    expect(await axe(container)).toHaveNoViolations()

    await user.click(option(audience.members))

    expect(stepTitles()).toEqual(memberTitles)
  })
})
