import { useMutation } from '@tanstack/react-query'

import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { accountCopy } from '@/data/es-AR/account'
import { saveFile } from '@/lib/saveFile'
import { ApiError } from '@/services/http'
import { EXPORT_FILENAME, exportMyData } from '@/services/users'

const copy = accountCopy.export

function errorMessage(error: unknown): string {
  if (error instanceof ApiError && error.code === 'rate_limited') return copy.errors.rate_limited
  return copy.errors.default
}

export function ExportDataCard() {
  const download = useMutation({
    mutationFn: exportMyData,
    onSuccess: ({ blob, filename }) => saveFile(blob, filename ?? EXPORT_FILENAME),
  })

  return (
    <Card className="flex flex-col items-start gap-4">
      <Heading level={4} as="h2">
        {copy.title}
      </Heading>
      <p className="text-ink-muted">{copy.description}</p>
      <Button variant="outline" onClick={() => download.mutate()} disabled={download.isPending}>
        {download.isPending ? copy.pending : copy.action}
      </Button>
      <output className="text-ink-muted">{download.isSuccess ? copy.done : ''}</output>
      {download.isError && (
        <p role="alert" className="text-error">
          {errorMessage(download.error)}
        </p>
      )}
    </Card>
  )
}
