import { type ComponentProps, lazy, Suspense } from 'react'
import { strings } from '../../strings'

const PdfViewer = lazy(() =>
  import('./PdfViewer').then((module) => ({ default: module.PdfViewer })),
)

/** The PDF viewer, loaded only when a document is opened: pdf.js is most of its weight. */
export function LazyPdfViewer(props: ComponentProps<typeof PdfViewer>) {
  return (
    <Suspense fallback={<p className="p-4 text-slate-500">{strings.viewer.loading}</p>}>
      <PdfViewer {...props} />
    </Suspense>
  )
}
