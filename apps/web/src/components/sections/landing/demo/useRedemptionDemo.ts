import { useReducer } from 'react'

import { exampleCredentialWords } from '@/data/es-AR/landing'
import { clock } from '@/lib/clock'

export type WordsError = 'empty' | 'wrong'

interface DemoState {
  // How many example credentials were used so far: picks the words and the QR drawing.
  round: number
  // When the current credential was redeemed; null while it is still unused.
  redeemedAt: number | null
  wordsError: WordsError | null
}

type DemoAction =
  | { type: 'redeemed'; at: number }
  | { type: 'rejected'; error: WordsError }
  | { type: 'edited' }
  | { type: 'renewed' }

const initialState: DemoState = { round: 0, redeemedAt: null, wordsError: null }

function reduce(state: DemoState, action: DemoAction): DemoState {
  switch (action.type) {
    case 'redeemed':
      return { ...state, redeemedAt: action.at, wordsError: null }
    case 'rejected':
      return { ...state, wordsError: action.error }
    case 'edited':
      return state.wordsError ? { ...state, wordsError: null } : state
    case 'renewed':
      return { round: state.round + 1, redeemedAt: null, wordsError: null }
  }
}

// As the counter compares them: no accents, any case, single spaces.
export function normalizeWords(value: string): string {
  return value.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim().split(/\s+/).join(' ')
}

export function exampleWords(round: number): string {
  return exampleCredentialWords[round % exampleCredentialWords.length] ?? exampleCredentialWords[0]
}

// The landing's example of a redemption: an example credential that is used once (scanned, or
// by typing its two words) and then renews. Everything stays in the browser.
export function useRedemptionDemo() {
  const [state, dispatch] = useReducer(reduce, initialState)
  const words = exampleWords(state.round)

  function redeem() {
    dispatch({ type: 'redeemed', at: clock.now() })
  }

  // False when the typed words aren't the credential's.
  function verify(typed: string): boolean {
    const value = normalizeWords(typed)
    if (value !== normalizeWords(words)) {
      dispatch({ type: 'rejected', error: value ? 'wrong' : 'empty' })
      return false
    }
    redeem()
    return true
  }

  return {
    ...state,
    words,
    scan: redeem,
    verify,
    clearWordsError: () => dispatch({ type: 'edited' }),
    renew: () => dispatch({ type: 'renewed' }),
  }
}
