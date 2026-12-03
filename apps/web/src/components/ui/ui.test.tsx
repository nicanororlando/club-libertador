import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { Badge } from './Badge'
import { Button } from './Button'
import { Card } from './Card'
import { Container } from './Container'
import { GlowPanel } from './GlowPanel'
import { Heading } from './Heading'
import { Section } from './Section'
import { TextField } from './TextField'

describe('Button', () => {
  it.each(['primary', 'lime', 'outline', 'ghost'] as const)(
    'renders the %s variant as an accessible button',
    async (variant) => {
      const { container } = render(<Button variant={variant}>Guardar</Button>)

      const button = screen.getByRole('button', { name: 'Guardar' })
      expect(button).toHaveAttribute('type', 'button')
      expect(await axe(container)).toHaveNoViolations()
    },
  )

  it('is accessible when disabled', async () => {
    const { container } = render(<Button disabled>Guardar</Button>)

    expect(screen.getByRole('button', { name: 'Guardar' })).toBeDisabled()
    expect(await axe(container)).toHaveNoViolations()
  })
})

describe('Heading', () => {
  it.each([1, 2, 3, 4] as const)('renders level %i as the matching heading element', (level) => {
    render(<Heading level={level}>Título</Heading>)

    expect(screen.getByRole('heading', { level, name: 'Título' })).toBeInTheDocument()
  })

  it('keeps the visual style of its level when rendered as another element', () => {
    render(
      <Heading level={1} as="h2">
        Título
      </Heading>,
    )

    expect(screen.getByRole('heading', { level: 2 })).toHaveClass('text-display')
  })
})

describe('Badge, Card, Container, Section and GlowPanel', () => {
  it('compose into an accessible page section', async () => {
    const { container } = render(
      <main>
        <Section aria-labelledby="titulo" tone="muted">
          <Heading level={2} id="titulo">
            Beneficios
          </Heading>
          <Card as="article">
            <Badge tone="teal">Nuevo</Badge>
            <Heading level={3}>Descuento</Heading>
          </Card>
        </Section>
        <Container size="wide">
          <GlowPanel>
            <Heading level={2}>Sumate</Heading>
          </GlowPanel>
        </Container>
      </main>,
    )

    expect(screen.getByRole('region', { name: 'Beneficios' })).toBeInTheDocument()
    expect(screen.getByRole('article')).toHaveTextContent('Nuevo')
    expect(await axe(container)).toHaveNoViolations()
  })

  it.each(['primary', 'teal', 'lime', 'neutral'] as const)('renders the %s badge', (tone) => {
    render(<Badge tone={tone}>Etiqueta</Badge>)

    expect(screen.getByText('Etiqueta')).toBeInTheDocument()
  })

  it('hides the GlowPanel decorations from assistive technologies', () => {
    const { container } = render(<GlowPanel>Contenido</GlowPanel>)

    expect(container.querySelectorAll('[aria-hidden="true"]')).toHaveLength(2)
  })

  it('renders an interactive card with the hover shadow', () => {
    render(<Card interactive>Tarjeta</Card>)

    expect(screen.getByText('Tarjeta')).toHaveClass('hover:shadow-card-hover')
  })
})

describe('TextField', () => {
  it('labels the input and links the hint', async () => {
    const { container } = render(<TextField label="Correo" hint="Te escribimos acá" type="email" />)

    const input = screen.getByRole('textbox', { name: 'Correo' })
    expect(input).toHaveAccessibleDescription('Te escribimos acá')
    expect(input).not.toHaveAttribute('aria-invalid')
    expect(await axe(container)).toHaveNoViolations()
  })

  it('marks the input invalid and announces the error', async () => {
    const { container } = render(<TextField label="Correo" error="Ingresá un correo válido" />)

    const input = screen.getByRole('textbox', { name: 'Correo' })
    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(input).toHaveAccessibleDescription('Ingresá un correo válido')
    expect(await axe(container)).toHaveNoViolations()
  })
})
