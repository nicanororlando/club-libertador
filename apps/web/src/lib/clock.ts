// "Now" for date rules in the UI (for example whether a free trial is still running); a module
// object so tests can pin it.
export const clock = {
  now(): number {
    return Date.now()
  },
}
