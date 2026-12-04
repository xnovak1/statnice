import * as Dialog from '@radix-ui/react-dialog'
import { type FormEvent, useState } from 'react'
import { Link } from 'react-router'
import type { AdminDocument, Topic } from '../../api/client'
import { paths } from '../../paths'
import { strings } from '../../strings'
import { DocumentStatusBadge } from '../documents/DocumentStatusBadge'
import { TopicMultiSelect } from '../topics/TopicMultiSelect'
import { TopicTags } from '../topics/TopicTags'
import { useTopics } from '../topics/useTopics'
import {
  DocumentTopicsRejectedError,
  type UploadOutcome,
  type UploadRejection,
  UploadRejectedError,
  useAdminDocuments,
  useDeleteDocument,
  useReindexDocuments,
  useSetDocumentTopics,
  useUploadDocuments,
} from './useAdminDocuments'

const dateFormat = new Intl.DateTimeFormat('cs-CZ', { dateStyle: 'medium', timeStyle: 'short' })

/**
 * The admin's documents (F2): upload PDF, HTML or Word files (several at once) with their exam topics (F6), see each document's
 * status and why it failed, change its topics, and delete it after confirming. Uploads are processed in the
 * background (L3): the list refreshes itself while a document is processing. Documents processed with
 * other settings than the current ones are marked outdated and re-indexed with one button (ADR-0002).
 */
export function AdminDocumentsPage() {
  return (
    <main className="mx-auto flex max-w-5xl flex-col gap-8 px-4 py-12">
      <h1 className="text-3xl font-bold tracking-tight text-slate-900">{strings.admin.heading}</h1>
      <UploadForm />
      <Reindex />
      <DocumentTable />
    </main>
  )
}

function UploadForm() {
  const [files, setFiles] = useState<File[]>([])
  // Kept between uploads, so the admin can upload many documents of the same topics in a row.
  const [topicIds, setTopicIds] = useState<string[]>([])
  // A new key clears the file input after an upload.
  const [inputKey, setInputKey] = useState(0)
  const topics = useTopics()
  const upload = useUploadDocuments()
  // A topic deleted meanwhile (in another tab) is not sent.
  const chosenTopicIds =
    topics.data === undefined
      ? topicIds
      : topicIds.filter((id) => topics.data.some((t) => t.id === id))

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (files.length === 0) {
      return
    }
    upload.mutate(
      { files, topicIds: chosenTopicIds },
      {
        onSuccess: () => {
          setFiles([])
          setInputKey((key) => key + 1)
        },
      },
    )
  }

  return (
    <section
      aria-labelledby="upload-heading"
      className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <h2 id="upload-heading" className="text-lg font-semibold text-slate-900">
        {strings.admin.upload.heading}
      </h2>
      <form onSubmit={handleSubmit} className="mt-4 flex flex-wrap items-end gap-4">
        <div className="w-full">
          <UploadTopics
            topics={topics.data}
            noTopics={topics.isSuccess && topics.data.length === 0}
            selected={chosenTopicIds}
            onChange={setTopicIds}
          />
        </div>
        <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
          {strings.admin.upload.file}
          <input
            key={inputKey}
            type="file"
            name="file"
            multiple
            accept={acceptedFiles}
            onChange={(event) => setFiles(Array.from(event.target.files ?? []))}
            className="text-sm font-normal text-slate-900 file:mr-3 file:rounded-md file:border file:border-slate-300 file:bg-white file:px-3 file:py-1.5 file:text-slate-700"
          />
        </label>
        <button
          type="submit"
          disabled={upload.isPending || files.length === 0}
          className="rounded-md bg-slate-900 px-4 py-2 font-medium text-white hover:bg-slate-700 disabled:opacity-60"
        >
          {upload.isPending ? strings.admin.upload.submitting : strings.admin.upload.submit}
        </button>
      </form>
      {upload.isError && (
        <p role="alert" className="mt-4 rounded-md bg-red-50 p-3 text-sm text-red-800">
          {strings.admin.upload.failed}
        </p>
      )}
      {upload.isSuccess && <UploadResult outcomes={upload.data} />}
    </section>
  )
}

/** What became of each file of the last upload: how many were accepted, and which were not and why. */
function UploadResult({ outcomes }: { outcomes: UploadOutcome[] }) {
  const accepted = outcomes.flatMap((outcome) =>
    outcome.document === null ? [] : [outcome.document],
  )
  const failed = outcomes.filter((outcome) => outcome.document === null)
  const s = strings.admin.upload

  return (
    <>
      {accepted.length > 0 && (
        <p role="status" className="mt-4 rounded-md bg-green-50 p-3 text-sm text-green-800">
          {accepted.length === 1 ? s.uploaded(accepted[0]!.name) : s.uploadedMany(accepted.length)}
        </p>
      )}
      {failed.length > 0 && (
        <ul role="alert" className="mt-4 rounded-md bg-red-50 p-3 text-sm text-red-800">
          {failed.map((outcome, index) => (
            <li key={index}>{s.failedFile(outcome.file, describeUploadError(outcome.error))}</li>
          ))}
        </ul>
      )}
    </>
  )
}

function describeUploadError(error: unknown): string {
  return error instanceof UploadRejectedError
    ? describeRejection(error.rejection)
    : strings.admin.upload.failed
}

/** The topics to assign the uploaded documents; without any yet, a pointer to the topics page. */
function UploadTopics({
  topics,
  noTopics,
  selected,
  onChange,
}: {
  topics: Topic[] | undefined
  noTopics: boolean
  selected: string[]
  onChange: (selected: string[]) => void
}) {
  const label = strings.admin.upload.topics

  if (noTopics) {
    return (
      <fieldset>
        <legend className="mb-1 text-sm font-medium text-slate-700">{label}</legend>
        <p className="text-sm text-slate-600">
          {strings.admin.upload.noTopics}{' '}
          <Link to={paths.adminTopics} className="font-medium underline hover:text-slate-900">
            {strings.admin.upload.createTopics}
          </Link>
        </p>
      </fieldset>
    )
  }
  return (
    <TopicMultiSelect label={label} topics={topics ?? []} selected={selected} onChange={onChange} />
  )
}

/** PDF, HTML and Word files (Word is converted to PDF by the backend), by extension and media type. */
const acceptedFiles = [
  '.pdf',
  'application/pdf',
  '.html',
  '.htm',
  'text/html',
  '.doc',
  'application/msword',
  '.docx',
  'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
].join(',')

function describeRejection(rejection: UploadRejection): string {
  switch (rejection.code) {
    case 'missingFile':
      return strings.admin.upload.missingFile
    case 'unsupportedFileType':
      return strings.admin.upload.unsupportedFileType
    case 'unknownTopic':
      return strings.admin.upload.unknownTopic
    case 'fileTooLarge':
      return strings.admin.upload.fileTooLarge(
        rejection.maxFileSizeBytes === null
          ? null
          : Math.floor(rejection.maxFileSizeBytes / (1024 * 1024)),
      )
  }
}

/** When documents are outdated, says so and queues them for re-indexing; then says how many were queued. */
function Reindex() {
  const documents = useAdminDocuments()
  const reindex = useReindexDocuments()
  const s = strings.admin.reindex
  const outdated = documents.data?.filter((d) => d.outdated).length ?? 0

  if (outdated === 0 && reindex.isIdle) {
    return null
  }
  return (
    <div className="flex flex-col gap-4">
      {outdated > 0 && (
        <section
          aria-labelledby="reindex-heading"
          className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-amber-300 bg-amber-50 p-6"
        >
          <div className="flex max-w-2xl flex-col gap-1">
            <h2 id="reindex-heading" className="text-lg font-semibold text-amber-900">
              {s.heading}
            </h2>
            <p className="text-sm text-amber-900">{s.description(outdated)}</p>
          </div>
          <button
            type="button"
            disabled={reindex.isPending}
            onClick={() => reindex.mutate()}
            className="rounded-md bg-amber-700 px-4 py-2 font-medium text-white hover:bg-amber-800 disabled:opacity-60"
          >
            {reindex.isPending ? s.running : s.button}
          </button>
        </section>
      )}
      {reindex.isError && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
          {s.failed}
        </p>
      )}
      {reindex.isSuccess && (
        <p role="status" className="rounded-md bg-green-50 p-3 text-sm text-green-800">
          {s.queued(reindex.data.queued)}
        </p>
      )}
    </div>
  )
}

function DocumentTable() {
  const documents = useAdminDocuments()
  const [deletedName, setDeletedName] = useState<string | null>(null)

  if (documents.isPending) {
    return <p className="text-slate-500">{strings.documents.loading}</p>
  }
  if (documents.isError) {
    return (
      <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
        {strings.documents.loadFailed}
      </p>
    )
  }
  const deletedStatus = deletedName !== null && (
    <p role="status" className="rounded-md bg-green-50 p-3 text-sm text-green-800">
      {strings.admin.deleteDocument.deleted(deletedName)}
    </p>
  )
  if (documents.data.length === 0) {
    return (
      <>
        {deletedStatus}
        <p className="text-slate-600">{strings.documents.empty}</p>
      </>
    )
  }

  return (
    <div className="flex flex-col gap-4">
      {deletedStatus}
      <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white shadow-sm">
        <table className="w-full text-left text-sm">
          <thead className="border-b border-slate-200 text-slate-500">
            <tr>
              <th className="px-4 py-3 font-medium">{strings.documents.name}</th>
              <th className="px-4 py-3 font-medium">{strings.documents.topics}</th>
              <th className="px-4 py-3 font-medium">{strings.documents.statusColumn}</th>
              <th className="px-4 py-3 font-medium">{strings.admin.details}</th>
              <th className="px-4 py-3 font-medium">{strings.admin.uploadedAt}</th>
              <th className="px-4 py-3 font-medium">
                <span className="sr-only">{strings.admin.actions}</span>
              </th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {documents.data.map((document) => (
              <tr key={document.id} className="align-top">
                <td className="px-4 py-3 font-medium text-slate-900">{document.name}</td>
                <td className="px-4 py-3">
                  <DocumentTopics document={document} />
                </td>
                <td className="px-4 py-3 whitespace-nowrap">
                  <DocumentStatusBadge status={document.status} />
                </td>
                <td className="px-4 py-3">
                  <Details document={document} />
                </td>
                <td className="px-4 py-3 whitespace-nowrap text-slate-600">
                  {dateFormat.format(new Date(document.uploadedAt))}
                </td>
                <td className="px-4 py-3 text-right">
                  <DeleteDocument
                    document={document}
                    onDeleted={() => setDeletedName(document.name)}
                  />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}

/** Deletes a document after the admin confirms in a dialog: the chatbot never uses or cites it again. */
function DeleteDocument({
  document,
  onDeleted,
}: {
  document: AdminDocument
  onDeleted: () => void
}) {
  const [open, setOpen] = useState(false)
  const remove = useDeleteDocument()
  const s = strings.admin.deleteDocument

  return (
    <Dialog.Root
      open={open}
      onOpenChange={(next) => {
        if (remove.isPending) return
        if (next) remove.reset()
        setOpen(next)
      }}
    >
      <Dialog.Trigger
        aria-label={s.label(document.name)}
        className="rounded-md border border-red-200 bg-white px-3 py-1.5 text-xs font-medium text-red-700 hover:bg-red-50"
      >
        {s.button}
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-slate-900/50" />
        <Dialog.Content
          role="alertdialog"
          className="fixed top-1/2 left-1/2 z-50 flex w-[calc(100vw-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 flex-col gap-4 rounded-xl bg-white p-6 shadow-xl"
        >
          <Dialog.Title className="text-lg font-semibold text-slate-900">{s.title}</Dialog.Title>
          <Dialog.Description className="text-sm text-slate-700">
            {s.description(document.name)}
          </Dialog.Description>
          {remove.isError && (
            <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
              {s.failed}
            </p>
          )}
          <div className="flex justify-end gap-2">
            <Dialog.Close
              disabled={remove.isPending}
              className="rounded-md border border-slate-300 bg-white px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50 disabled:opacity-60"
            >
              {s.cancel}
            </Dialog.Close>
            <button
              type="button"
              disabled={remove.isPending}
              onClick={() =>
                remove.mutate(document, {
                  onSuccess: () => {
                    setOpen(false)
                    onDeleted()
                  },
                })
              }
              className="rounded-md bg-red-700 px-4 py-2 text-sm font-medium text-white hover:bg-red-800 disabled:opacity-60"
            >
              {remove.isPending ? s.deleting : s.confirm}
            </button>
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}

/** A document's topics, and an editor to change them. */
function DocumentTopics({ document }: { document: AdminDocument }) {
  const [editing, setEditing] = useState(false)
  const [selected, setSelected] = useState<string[]>([])
  const topics = useTopics()
  const setTopics = useSetDocumentTopics()
  const s = strings.admin.documentTopics

  if (!editing) {
    return (
      <div className="flex flex-col items-start gap-2">
        <TopicTags topics={document.topics} />
        <button
          type="button"
          aria-label={s.editLabel(document.name)}
          onClick={() => {
            setSelected(document.topics.map((t) => t.id))
            setTopics.reset()
            setEditing(true)
          }}
          className="text-xs font-medium text-slate-600 underline hover:text-slate-900"
        >
          {s.edit}
        </button>
      </div>
    )
  }

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault()
        setTopics.mutate(
          { documentId: document.id, topicIds: selected },
          { onSuccess: () => setEditing(false) },
        )
      }}
      className="flex min-w-48 flex-col gap-3"
    >
      <TopicMultiSelect
        label={s.legend(document.name)}
        hideLabel
        topics={topics.data ?? []}
        selected={selected}
        onChange={setSelected}
      />
      <div className="flex gap-2">
        <button
          type="submit"
          disabled={setTopics.isPending}
          className="rounded-md bg-slate-900 px-3 py-1.5 text-xs font-medium text-white hover:bg-slate-700 disabled:opacity-60"
        >
          {s.save}
        </button>
        <button
          type="button"
          onClick={() => setEditing(false)}
          className="rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50"
        >
          {s.cancel}
        </button>
      </div>
      {setTopics.isError && (
        <p role="alert" className="rounded-md bg-red-50 p-2 text-xs text-red-800">
          {setTopics.error instanceof DocumentTopicsRejectedError
            ? s.rejected[setTopics.error.code]
            : s.failed}
        </p>
      )}
    </form>
  )
}

function Details({ document }: { document: AdminDocument }) {
  if (document.failure) {
    const failure =
      document.failure === 'noExtractableText' && document.format === 'html'
        ? strings.admin.failures.noExtractableTextHtml
        : strings.admin.failures[document.failure]
    return <span className="text-red-800">{failure}</span>
  }
  if (document.processedWith) {
    const { embeddingModel, chunkLength, chunkOverlap } = document.processedWith
    return (
      <div className="flex flex-col items-start gap-1">
        {document.outdated && (
          <span
            title={strings.admin.outdatedTitle}
            className="rounded-full bg-amber-100 px-2 py-0.5 text-xs font-medium text-amber-900"
          >
            {strings.admin.outdated}
          </span>
        )}
        <span className="text-slate-600">
          {strings.admin.processedWith(embeddingModel, chunkLength, chunkOverlap)}
        </span>
      </div>
    )
  }
  return null
}
