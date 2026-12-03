type ClassValue = string | false | null | undefined

// Joins class names, skipping falsy values. Variant maps keep conflicting utilities apart,
// so no merge step is needed.
export function cn(...classes: ClassValue[]): string {
  return classes.filter(Boolean).join(' ')
}
