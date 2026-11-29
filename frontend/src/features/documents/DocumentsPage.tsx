import { Link, useSearchParams } from 'react-router'
import { documentFileUrl } from '../../api/client'
import { documentPath } from '../../paths'
import { strings } from '../../strings'
import { TopicTags } from '../topics/TopicTags'
import { useTopics } from '../topics/useTopics'
import { DocumentStatusBadge } from './DocumentStatusBadge'
import { useDocuments } from './useDocuments'

/** The address parameter that holds the chosen topic's id, so a filtered list can be shared. */
const topicParam = 'topic'

/**
 * The public document list (F3): anyone can see, open and download every document, and filter by topic
 * (F6).
 */
export function DocumentsPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const topicId = searchParams.get(topicParam)
  const documents = useDocuments(topicId)

  return (
    <main className="mx-auto flex max-w-4xl flex-col gap-6 px-4 py-12">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <h1 className="text-3xl font-bold tracking-tight text-slate-900">
          {strings.documents.heading}
        </h1>
        <TopicFilter
          topicId={topicId}
          onChange={(id) => setSearchParams(id === null ? {} : { [topicParam]: id })}
        />
      </div>
      {documents.isPending && <p className="text-slate-500">{strings.documents.loading}</p>}
      {documents.isError && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
          {strings.documents.loadFailed}
        </p>
      )}
      {documents.isSuccess && documents.data.length === 0 && (
        <p className="text-slate-600">
          {topicId === null ? strings.documents.empty : strings.documents.emptyForTopic}
        </p>
      )}
      {documents.isSuccess && documents.data.length > 0 && (
        <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white shadow-sm">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-slate-200 text-slate-500">
              <tr>
                <th className="px-4 py-3 font-medium">{strings.documents.name}</th>
                <th className="px-4 py-3 font-medium">{strings.documents.topics}</th>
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
                  <td className="px-4 py-3 font-medium text-slate-900">
                    <Link
                      to={documentPath(document.id)}
                      className="underline-offset-2 hover:underline"
                    >
                      {document.name}
                    </Link>
                  </td>
                  <td className="px-4 py-3">
                    <TopicTags topics={document.topics} />
                  </td>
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

/** Chooses one exam topic to list the documents of, or all of them. */
function TopicFilter({
  topicId,
  onChange,
}: {
  topicId: string | null
  onChange: (topicId: string | null) => void
}) {
  const topics = useTopics()

  return (
    <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
      {strings.topicSelect.label}
      <select
        value={topicId ?? ''}
        onChange={(event) => onChange(event.target.value === '' ? null : event.target.value)}
        className="min-w-56 rounded-md border border-slate-300 bg-white px-3 py-2 font-normal text-slate-900"
      >
        <option value="">{strings.topicSelect.all}</option>
        {topics.data?.map((topic) => (
          <option key={topic.id} value={topic.id}>
            {topic.name}
          </option>
        ))}
      </select>
    </label>
  )
}
