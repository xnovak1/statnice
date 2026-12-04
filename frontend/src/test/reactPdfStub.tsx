import { type ReactNode, useEffect } from 'react'

/**
 * Stands in for `react-pdf` in jsdom, which cannot run pdf.js (no canvas, no workers). Use it with
 * `vi.mock('react-pdf', () => import('../../test/reactPdfStub'))`. The document "loads" with the pages
 * of `stubPdf.pages` (sizes in PDF points) and records which files were opened; the end-to-end test
 * renders real PDFs.
 */
export const stubPdf = {
  pages: [] as { width: number; height: number }[],
  opened: [] as string[],
  fail: false,
  /** Whether a page reports its render as done at once; when false, `finishRendering` does it. */
  renderPages: true,
  pending: [] as (() => void)[],
  finishRendering() {
    this.pending.splice(0).forEach((done) => done())
  },
  reset() {
    this.pages = [a4, a4, a4]
    this.opened = []
    this.fail = false
    this.renderPages = true
    this.pending = []
  },
}

const a4 = { width: 595, height: 842 }
stubPdf.reset()

export const pdfjs = { GlobalWorkerOptions: { workerSrc: '' } }

export function Document({
  file,
  onLoadSuccess,
  onLoadError,
  children,
}: {
  file: string
  onLoadSuccess?: (pdf: unknown) => void
  onLoadError?: (error: Error) => void
  children?: ReactNode
}) {
  useEffect(() => {
    stubPdf.opened.push(file)
    if (stubPdf.fail) {
      onLoadError?.(new Error('Invalid PDF structure.'))
      return
    }
    const pages = [...stubPdf.pages]
    onLoadSuccess?.({
      numPages: pages.length,
      getPage: async (pageNumber: number) => ({
        getViewport: () => pages[pageNumber - 1],
      }),
    })
    // Loads once per file, like react-pdf.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [file])
  return <div>{children}</div>
}

export function Page({
  pageNumber,
  width,
  onRenderSuccess,
}: {
  pageNumber: number
  width?: number
  onRenderSuccess?: () => void
}) {
  useEffect(() => {
    if (stubPdf.renderPages) onRenderSuccess?.()
    else if (onRenderSuccess) stubPdf.pending.push(onRenderSuccess)
    // Reports once per mounted page, like react-pdf's first render.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  return <div data-testid="pdf-page" data-page-number={pageNumber} data-width={width} />
}
