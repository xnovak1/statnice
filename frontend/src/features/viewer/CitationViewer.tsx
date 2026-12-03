import * as Dialog from '@radix-ui/react-dialog'
import { type Citation, documentFileUrl } from '../../api/client'
import { strings } from '../../strings'
import { DownloadLink } from './DownloadLink'
import { HtmlViewer } from './HtmlViewer'
import { LazyPdfViewer } from './LazyPdfViewer'
import { unavailableMessage, useDocument } from './useDocument'

/**
 * The cited document in a dialog over the chat, scrolled to the cited passage with it highlighted
 * (F4): the lines of a PDF, or the cited elements of an HTML document. The chat stays as it is
 * underneath; `citation` null closes it. A document the admin has since deleted (an old answer), or one that is
 * not ready (being processed again, or failed), gets a message instead of a viewer that cannot load it.
 */
export function CitationViewer({
  citation,
  label,
  onClose,
}: {
  citation: Citation | null
  /** The citation as its chip names it, e.g. the document and page. */
  label: string
  onClose: () => void
}) {
  // Whether the document still exists; until a citation is opened, there is nothing to ask about.
  const document = useDocument(citation?.documentId ?? '', citation !== null)
  const unavailable = document.isSuccess ? unavailableMessage(document.data) : null

  return (
    <Dialog.Root open={citation !== null} onOpenChange={(open) => !open && onClose()}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-slate-900/50" />
        <Dialog.Content
          aria-describedby={undefined}
          className="fixed inset-2 z-50 mx-auto flex max-w-6xl flex-col overflow-hidden rounded-xl bg-white shadow-xl sm:inset-6"
        >
          {citation !== null && (
            <>
              <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 px-4 py-3">
                <Dialog.Title className="text-lg font-semibold text-slate-900">
                  {label}
                </Dialog.Title>
                <div className="flex items-center gap-4">
                  {unavailable === null && (
                    <DownloadLink id={citation.documentId} name={citation.documentName} />
                  )}
                  <Dialog.Close className="rounded-md border border-slate-300 px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50">
                    {strings.viewer.close}
                  </Dialog.Close>
                </div>
              </div>
              <div className="min-h-0 flex-1">
                {document.isPending ? (
                  <p className="p-4 text-slate-500">{strings.viewer.loading}</p>
                ) : unavailable !== null ? (
                  <p role="alert" className="m-4 rounded-md bg-red-50 p-3 text-red-800">
                    {unavailable}
                  </p>
                ) : citation.documentFormat === 'html' ? (
                  <HtmlViewer
                    documentId={citation.documentId}
                    title={citation.documentName}
                    anchors={citation.anchors}
                  />
                ) : (
                  <LazyPdfViewer
                    file={documentFileUrl(citation.documentId)}
                    highlights={citation.regions}
                    page={citation.page === null ? undefined : Number(citation.page)}
                  />
                )}
              </div>
            </>
          )}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
