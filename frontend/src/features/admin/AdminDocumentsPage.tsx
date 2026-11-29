import { type FormEvent, useState } from 'react'
import type { AdminDocument } from '../../api/client'
import { strings } from '../../strings'
import { DocumentStatusBadge } from '../documents/DocumentStatusBadge'
import {
  type UploadRejection,
  UploadRejectedError,
  useAdminDocuments,
  useUploadDocument,
} from './useAdminDocuments'

const dateFormat = new Intl.DateTimeFormat('cs-CZ', { dateStyle: 'medium', timeStyle: 'short' })

/** The admin's documents (F2): upload a PDF or Word file, and see each document's status and why it failed. */
export function AdminDocumentsPage() {
  return (
    <main className="mx-auto flex max-w-5xl flex-col gap-8 px-4 py-12">
      <h1 className="text-3xl font-bold tracking-tight text-slate-900">{strings.admin.heading}</h1>
      <UploadForm />
      <DocumentTable />
    </main>
  )
}

function UploadForm() {
  const [file, setFile] = useState<File | null>(null)
  // A new key clears the file input after an upload.
  const [inputKey, setInputKey] = useState(0)
  const upload = useUploadDocument()

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (file === null) {
      return
    }
    upload.mutate(file, {
      onSuccess: () => {
        setFile(null)
        setInputKey((key) => key + 1)
      },
    })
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
        <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
          {strings.admin.upload.file}
          <input
            key={inputKey}
            type="file"
            name="file"
            accept={acceptedFiles}
            onChange={(event) => setFile(event.target.files?.[0] ?? null)}
            className="text-sm font-normal text-slate-900 file:mr-3 file:rounded-md file:border file:border-slate-300 file:bg-white file:px-3 file:py-1.5 file:text-slate-700"
          />
        </label>
        <button
          type="submit"
          disabled={upload.isPending || file === null}
          className="rounded-md bg-slate-900 px-4 py-2 font-medium text-white hover:bg-slate-700 disabled:opacity-60"
        >
          {upload.isPending ? strings.admin.upload.submitting : strings.admin.upload.submit}
        </button>
      </form>
      {upload.isError && (
        <p role="alert" className="mt-4 rounded-md bg-red-50 p-3 text-sm text-red-800">
          {upload.error instanceof UploadRejectedError
            ? describeRejection(upload.error.rejection)
            : strings.admin.upload.failed}
        </p>
      )}
      {upload.isSuccess && (
        <p role="status" className="mt-4 rounded-md bg-green-50 p-3 text-sm text-green-800">
          {upload.data.status === 'failed'
            ? strings.admin.upload.uploadedButFailed(upload.data.name)
            : strings.admin.upload.uploaded(upload.data.name)}
        </p>
      )}
    </section>
  )
}

/** PDF and Word files (Word is converted to PDF by the backend), by extension and media type. */
const acceptedFiles = [
  '.pdf',
  'application/pdf',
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
    case 'invalidPdf':
      return strings.admin.upload.invalidPdf
    case 'invalidWord':
      return strings.admin.upload.invalidWord
    case 'conversionFailed':
      return strings.admin.upload.conversionFailed
    case 'fileTooLarge':
      return strings.admin.upload.fileTooLarge(
        rejection.maxFileSizeBytes === null
          ? null
          : Math.floor(rejection.maxFileSizeBytes / (1024 * 1024)),
      )
  }
}

function DocumentTable() {
  const documents = useAdminDocuments()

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
  if (documents.data.length === 0) {
    return <p className="text-slate-600">{strings.documents.empty}</p>
  }

  return (
    <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white shadow-sm">
      <table className="w-full text-left text-sm">
        <thead className="border-b border-slate-200 text-slate-500">
          <tr>
            <th className="px-4 py-3 font-medium">{strings.documents.name}</th>
            <th className="px-4 py-3 font-medium">{strings.documents.statusColumn}</th>
            <th className="px-4 py-3 font-medium">{strings.admin.details}</th>
            <th className="px-4 py-3 font-medium">{strings.admin.uploadedAt}</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100">
          {documents.data.map((document) => (
            <tr key={document.id} className="align-top">
              <td className="px-4 py-3 font-medium text-slate-900">{document.name}</td>
              <td className="px-4 py-3 whitespace-nowrap">
                <DocumentStatusBadge status={document.status} />
              </td>
              <td className="px-4 py-3">
                <Details document={document} />
              </td>
              <td className="px-4 py-3 whitespace-nowrap text-slate-600">
                {dateFormat.format(new Date(document.uploadedAt))}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function Details({ document }: { document: AdminDocument }) {
  if (document.failure) {
    return <span className="text-red-800">{strings.admin.failures[document.failure]}</span>
  }
  if (document.processedWith) {
    const { embeddingModel, chunkLength, chunkOverlap } = document.processedWith
    return (
      <span className="text-slate-600">
        {strings.admin.processedWith(embeddingModel, chunkLength, chunkOverlap)}
      </span>
    )
  }
  return null
}
