import { Button } from './Button'

interface LoadErrorProps {
  message: string
  retryLabel: string
  onRetry: () => void
}

// A failed load in a section: says what failed and offers to try again.
export function LoadError({ message, retryLabel, onRetry }: LoadErrorProps) {
  return (
    <div role="alert" className="flex flex-col items-start gap-4">
      <p className="text-error">{message}</p>
      <Button variant="outline" onClick={onRetry}>
        {retryLabel}
      </Button>
    </div>
  )
}
