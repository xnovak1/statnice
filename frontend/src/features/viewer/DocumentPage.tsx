import { Link, useParams, useSearchParams } from 'react-router'
import { documentFileUrl } from '../../api/client'
import { paths } from '../../paths'
import { strings } from '../../strings'
import { LazyPdfViewer } from './LazyPdfViewer'
import { useDocument } from './useDocument'

/** The address parameter with the page to open the document at. */
const pageParam = 'page'

/** A document in the in-app viewer, open to everyone (F3); `?page=n` opens it at that page. */
export function DocumentPage() {
  const { id = '' } = useParams()
  const [searchParams] = useSearchParams()
  const page = Number(searchParams.get(pageParam))
  const document = useDocument(id)

  return (
    <main className="mx-auto flex h-[calc(100dvh-3.5rem)] max-w-6xl flex-col gap-4 px-4 py-6">
      <Link to={paths.documents} className="text-sm text-slate-600 underline hover:text-slate-900">
        {strings.viewer.backToDocuments}
      </Link>
      {document.isPending && <p className="text-slate-500">{strings.viewer.loading}</p>}
      {document.isError && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
          {strings.viewer.loadFailed}
        </p>
      )}
      {document.isSuccess && document.data === null && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
          {strings.viewer.notFound}
        </p>
      )}
      {document.isSuccess && document.data !== null && (
        <>
          <div className="flex flex-wrap items-baseline justify-between gap-2">
            <h1 className="text-2xl font-bold tracking-tight text-slate-900">
              {document.data.name}
            </h1>
            <DownloadLink id={document.data.id} name={document.data.name} />
          </div>
          <div className="min-h-0 flex-1 overflow-hidden rounded-xl border border-slate-200">
            <LazyPdfViewer
              file={documentFileUrl(document.data.id)}
              page={Number.isInteger(page) && page > 0 ? page : undefined}
            />
          </div>
        </>
      )}
    </main>
  )
}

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
