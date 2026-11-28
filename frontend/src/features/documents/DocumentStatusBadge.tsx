import type { DocumentStatus } from '../../api/client'
import { strings } from '../../strings'

const colours: Record<DocumentStatus, string> = {
  processing: 'bg-amber-100 text-amber-800',
  ready: 'bg-green-100 text-green-800',
  failed: 'bg-red-100 text-red-800',
}

export function DocumentStatusBadge({ status }: { status: DocumentStatus }) {
  return (
    <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${colours[status]}`}>
      {strings.documents.statuses[status]}
    </span>
  )
}
