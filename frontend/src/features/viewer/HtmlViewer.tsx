import { useQuery } from '@tanstack/react-query'
import { documentFileUrl } from '../../api/client'
import { strings } from '../../strings'
import { highlightAnchors } from './htmlHighlights'

/**
 * An HTML document in the in-app viewer (F3). The backend stores it sanitized; it is still shown in a
 * sandboxed frame without `allow-scripts`, so nothing in it can run. `allow-same-origin` only lets this
 * page reach into the frame to highlight the elements a citation's `anchors` name and scroll to them (F4).
 */
export function HtmlViewer({
  documentId,
  title,
  anchors = [],
}: {
  documentId: string
  /** Names the frame for assistive technology: the document's name. */
  title: string
  anchors?: readonly string[]
}) {
  const html = useQuery({
    queryKey: ['documents', 'file', documentId],
    queryFn: async ({ signal }) => {
      const response = await fetch(documentFileUrl(documentId), { signal })
      if (!response.ok)
        throw new Error(`GET ${documentFileUrl(documentId)} failed with ${response.status}`)
      return response.text()
    },
  })

  if (html.isPending) return <p className="p-4 text-slate-500">{strings.viewer.loading}</p>
  if (html.isError) {
    return (
      <p role="alert" className="m-4 rounded-md bg-red-50 p-3 text-red-800">
        {strings.viewer.fileFailed}
      </p>
    )
  }

  return (
    <iframe
      title={title}
      sandbox="allow-same-origin"
      srcDoc={html.data}
      className="h-full w-full bg-white"
      onLoad={(event) => {
        const document = event.currentTarget.contentDocument
        if (document === null || anchors.length === 0) return
        highlightAnchors(document, anchors)?.scrollIntoView({ block: 'center' })
      }}
    />
  )
}
