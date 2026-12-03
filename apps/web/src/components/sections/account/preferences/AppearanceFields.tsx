import { RadioFieldset } from '@/components/ui/RadioFieldset'
import { accountCopy } from '@/data/es-AR/account'
import { usePrefersDarkScheme } from '@/hooks/usePrefersDarkScheme'
import type { TextSizePreference, ThemePreference } from '@/services/api-types'

const copy = accountCopy.preferences

const themes: readonly ThemePreference[] = ['SYSTEM', 'LIGHT', 'DARK']
const textSizes: readonly TextSizePreference[] = ['NORMAL', 'LARGE']

interface AppearanceFieldsProps {
  theme: ThemePreference
  textSize: TextSizePreference
  onThemeChange: (theme: ThemePreference) => void
  onTextSizeChange: (textSize: TextSizePreference) => void
}

// Theme (following the device, which shows what it is now, or fixed) and text size.
export function AppearanceFields({
  theme,
  textSize,
  onThemeChange,
  onTextSizeChange,
}: AppearanceFieldsProps) {
  const systemNow = copy.theme.systemNow[usePrefersDarkScheme() ? 'dark' : 'light']
  const themeOptions = themes.map((value) => ({
    value,
    label:
      value === 'SYSTEM' ? `${copy.theme.options.SYSTEM} ${systemNow}` : copy.theme.options[value],
  }))
  const textSizeOptions = textSizes.map((value) => ({
    value,
    label: copy.textSize.options[value],
  }))
  return (
    <>
      <RadioFieldset
        legend={copy.theme.legend}
        options={themeOptions}
        value={theme}
        onChange={onThemeChange}
      />
      <RadioFieldset
        legend={copy.textSize.legend}
        options={textSizeOptions}
        value={textSize}
        onChange={onTextSizeChange}
      />
    </>
  )
}
