import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

import { describe, expect, it } from 'vitest'

import { tokens, type ColorToken } from './tokens'

type Palette = Record<ColorToken, string>

function expectedVariables(): Record<string, string> {
  const variables: Record<string, string> = {}
  const add = (prefix: string, group: Record<string, string>) => {
    for (const [name, value] of Object.entries(group)) variables[`--${prefix}-${name}`] = value
  }
  add('color', tokens.colors)
  add('font', tokens.fonts)
  add('radius', tokens.radius)
  add('shadow', tokens.shadows)
  add('ease', tokens.ease)
  add('duration', tokens.durations)
  add('container', tokens.containers)
  add('spacing', tokens.spacing)
  add('breakpoint', tokens.breakpoints)
  for (const [name, role] of Object.entries(tokens.text)) {
    variables[`--text-${name}`] = role.size
    variables[`--text-${name}--line-height`] = role.lineHeight
    variables[`--text-${name}--letter-spacing`] = role.letterSpacing
    variables[`--text-${name}--font-weight`] = role.fontWeight
  }
  return variables
}

function colorVariables(palette: Palette): Record<string, string> {
  return Object.fromEntries(
    Object.entries(palette).map(([name, value]) => [`--color-${name}`, value]),
  )
}

const themeCss = readFileSync(join(dirname(fileURLToPath(import.meta.url)), 'theme.css'), 'utf8')

// The declarations of the first rule whose prelude ends with `selector` (no nested blocks inside).
function blockVariables(selector: string): Record<string, string> {
  const start = themeCss.indexOf(`${selector} {`)
  if (start < 0) throw new Error(`theme.css has no "${selector}" block`)
  const body = themeCss.slice(start, themeCss.indexOf('}', start))
  const variables: Record<string, string> = {}
  for (const match of body.matchAll(/(--[\w-]+)\s*:\s*([^;]+);/g)) {
    const [, name = '', value = ''] = match
    if (value.trim() === 'initial') continue
    variables[name] = value.replace(/\s+/g, ' ').trim()
  }
  return variables
}

function luminance(hex: string): number {
  const [red = 0, green = 0, blue = 0] = [1, 3, 5].map((index) => {
    const channel = Number.parseInt(hex.slice(index, index + 2), 16) / 255
    return channel <= 0.03928 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue
}

function contrast(foreground: string, background: string): number {
  const [lighter, darker] = [luminance(foreground), luminance(background)].toSorted((a, b) => b - a)
  return ((lighter ?? 0) + 0.05) / ((darker ?? 0) + 0.05)
}

// design-system.md › Required WCAG AA pairs (text on background, at least 4.5:1).
const requiredPairs: [ColorToken, ColorToken][] = [
  ['ink', 'surface'],
  ['ink-muted', 'surface'],
  ['ink-subtle', 'surface'],
  ['ink-subtle', 'surface-muted'],
  ['surface', 'primary'],
  ['surface', 'primary-hover'],
  ['deep-end', 'lime'],
  ['primary', 'primary-soft'],
  ['primary', 'surface'],
  ['teal', 'teal-soft'],
  ['error', 'surface'],
]

describe('design tokens', () => {
  it('theme.css declares exactly the values of tokens.ts', () => {
    expect(blockVariables('@theme')).toEqual(expectedVariables())
  })

  it('the light scope re-applies the light palette', () => {
    expect(blockVariables("[data-theme='light']")).toEqual(colorVariables(tokens.colors))
  })

  it('the dark theme and the dark system setting apply the dark palette', () => {
    expect(Object.keys(tokens.darkColors)).toEqual(Object.keys(tokens.colors))
    expect(blockVariables(":root[data-theme='dark']")).toEqual(colorVariables(tokens.darkColors))
    expect(blockVariables(":root:not([data-theme='light'])")).toEqual(
      colorVariables(tokens.darkColors),
    )
  })

  it.each([
    ['light', tokens.colors],
    ['dark', tokens.darkColors],
  ] as const)('the %s palette meets WCAG AA on every required pair', (_name, palette) => {
    for (const [foreground, background] of requiredPairs) {
      expect
        .soft(contrast(palette[foreground], palette[background]), `${foreground} on ${background}`)
        .toBeGreaterThanOrEqual(4.5)
    }
  })

  it('keeps the light text readable on the always-dark panels', () => {
    expect(contrast(tokens.colors.surface, tokens.colors.deep)).toBeGreaterThanOrEqual(4.5)
  })
})
