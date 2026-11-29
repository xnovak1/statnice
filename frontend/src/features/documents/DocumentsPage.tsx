import { documentFileUrl } from '../../api/client'
import { strings } from '../../strings'
import { DocumentStatusBadge } from './DocumentStatusBadge'
import { useDocuments } from './useDocuments'

/** The public document list (F3): anyone can see and download every document. */
export function DocumentsPage() {
  const documents = useDocuments()

  return (
    <main className="mx-auto flex max-w-4xl flex-col gap-6 px-4 py-12">
      <h1 className="text-3xl font-bold tracking-tight text-slate-900">
        {strings.documents.heading}
      </h1>
      {documents.isPending && <p className="text-slate-500">{strings.documents.loading}</p>}
      {documents.isError && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
          {strings.documents.loadFailed}
        </p>
      )}
      {documents.isSuccess && documents.data.length === 0 && (
        <p className="text-slate-600">{strings.documents.empty}</p>
      )}
      {documents.isSuccess && documents.data.length > 0 && (
        <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white shadow-sm">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-slate-200 text-slate-500">
              <tr>
                <th className="px-4 py-3 font-medium">{strings.documents.name}</th>
                <th className="px-4 py-3 font-medium">{strings.documents.format}</th>
                <th className="px-4 py-3 font-medium">{strings.documents.statusColumn}</th>
                <th className="px-4 py-3">
                  <span className="sr-only">{strings.documents.download}</span>
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {documents.data.map((document) => (
                <tr key={document.id}>
                  <td className="px-4 py-3 font-medium text-slate-900">{document.name}</td>
                  <td className="px-4 py-3 text-slate-600">
                    {document.originalFormat === document.format
                      ? strings.documents.formats[document.format]
                      : strings.documents.converted(
                          strings.documents.formats[document.originalFormat],
                          strings.documents.formats[document.format],
                        )}
                  </td>
                  <td className="px-4 py-3">
                    <DocumentStatusBadge status={document.status} />
                  </td>
                  <td className="px-4 py-3 text-right">
                    <a
                      href={documentFileUrl(document.id)}
                      aria-label={strings.documents.downloadLabel(document.name)}
                      className="font-medium text-slate-700 underline hover:text-slate-900"
                    >
                      {strings.documents.download}
                    </a>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </main>
  )
}
