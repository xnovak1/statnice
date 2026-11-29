import { documentFileUrl } from '../../api/client'
import { strings } from '../../strings'

/** Downloads the document's stored file (a PDF for Word uploads). */
export function DownloadLink({ id, name }: { id: string; name: string }) {
  return (
    <a
      href={documentFileUrl(id)}
      aria-label={strings.documents.downloadLabel(name)}
      className="text-sm font-medium text-slate-700 underline hover:text-slate-900"
    >
      {strings.documents.download}
    </a>
  )
}
