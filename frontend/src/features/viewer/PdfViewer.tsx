import workerUrl from 'pdfjs-dist/build/pdf.worker.min.mjs?url'
import { type RefObject, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { Document, Page, pdfjs } from 'react-pdf'
import 'react-pdf/dist/Page/TextLayer.css'
import { strings } from '../../strings'
import { highlightBoxes, type PageSize, type Region } from './highlights'

pdfjs.GlobalWorkerOptions.workerSrc = workerUrl

/** Zoom factors to step through; 1 fits the page to the viewer's width. */
const zoomLevels = [0.5, 0.75, 1, 1.25, 1.5, 2, 3] as const
const defaultZoom = zoomLevels.indexOf(1)

/** The widest a page is shown at zoom 1, so it stays readable on wide screens. */
const maxFitWidth = 960

/** Room around the pages inside the scrolling area. */
const gutter = 32

/** What pdf.js gives once the document is loaded; only what the viewer uses. */
type LoadedPdf = {
  numPages: number
  getPage: (
    pageNumber: number,
  ) => Promise<{ getViewport: (options: { scale: number }) => PageSize }>
}

/**
 * Shows a PDF page by page (pdf.js through react-pdf) with zoom, opened at `page`, or at the first of
 * `highlights` when they are given, which are drawn over the text (F4). Pages are laid out at their
 * own proportions before they render, so scrolling to one is exact, and only pages near the visible
 * part are rendered.
 */
export function PdfViewer({
  file,
  page,
  highlights = [],
}: {
  file: string
  page?: number
  highlights?: readonly Region[]
}) {
  const [pages, setPages] = useState<PageSize[] | null>(null)
  const [failed, setFailed] = useState(false)
  const [zoom, setZoom] = useState<number>(defaultZoom)
  const scroller = useRef<HTMLDivElement>(null)
  const availableWidth = useElementWidth(scroller)
  const pageWidth = Math.round(
    Math.min(Math.max(availableWidth - gutter, 200), maxFitWidth) * zoomLevels[zoom],
  )
  const targetPage = page ?? (highlights.length > 0 ? Number(highlights[0].page) : undefined)
  const keepInView = useZoomAnchor(scroller, pageWidth)

  function zoomTo(level: number) {
    keepInView()
    setZoom(Math.min(Math.max(level, 0), zoomLevels.length - 1))
  }

  async function loaded(pdf: LoadedPdf) {
    const sizes = await Promise.all(
      Array.from({ length: pdf.numPages }, async (_, index) => {
        const { width, height } = (await pdf.getPage(index + 1)).getViewport({ scale: 1 })
        return { width, height }
      }),
    )
    setPages(sizes)
  }

  // Once the pages are laid out, go to the cited passage (centred) or the requested page.
  useEffect(() => {
    if (pages === null || targetPage === undefined) return
    const container = scroller.current
    const highlight = container?.querySelector(`[data-page="${targetPage}"] [data-highlight]`)
    if (highlight) {
      highlight.scrollIntoView({ block: 'center' })
    } else {
      container?.querySelector(`[data-page="${targetPage}"]`)?.scrollIntoView({ block: 'start' })
    }
    // Only when the document has loaded, not again after every zoom.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pages])

  return (
    <div className="flex h-full min-h-0 flex-col">
      <div
        role="toolbar"
        aria-label={strings.viewer.zoom}
        className="flex items-center justify-end gap-2 border-b border-slate-200 bg-white px-3 py-2 text-sm"
      >
        <ToolbarButton
          label={strings.viewer.zoomOut}
          disabled={zoom === 0}
          onClick={() => zoomTo(zoom - 1)}
        >
          −
        </ToolbarButton>
        <span className="w-14 text-center text-slate-600 tabular-nums">
          {strings.viewer.zoomLevel(Math.round(zoomLevels[zoom] * 100))}
        </span>
        <ToolbarButton
          label={strings.viewer.zoomIn}
          disabled={zoom === zoomLevels.length - 1}
          onClick={() => zoomTo(zoom + 1)}
        >
          +
        </ToolbarButton>
      </div>
      <div ref={scroller} className="min-h-0 flex-1 overflow-auto bg-slate-100 p-4">
        {failed && (
          <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
            {strings.viewer.fileFailed}
          </p>
        )}
        {!failed && pages === null && <p className="text-slate-500">{strings.viewer.loading}</p>}
        <Document
          file={file}
          onLoadSuccess={(pdf) =>
            void loaded(pdf as unknown as LoadedPdf).catch(() => setFailed(true))
          }
          onLoadError={() => setFailed(true)}
          loading={null}
          error={null}
        >
          {pages !== null && (
            <div aria-label={strings.viewer.pages} className="flex flex-col items-center gap-4">
              {pages.map((size, index) => (
                <PdfPage
                  key={index + 1}
                  pageNumber={index + 1}
                  size={size}
                  width={pageWidth}
                  highlights={highlights}
                  scroller={scroller}
                />
              ))}
            </div>
          )}
        </Document>
      </div>
    </div>
  )
}

/** One page at the given width, rendered once it nears the visible part, with its highlights on top. */
function PdfPage({
  pageNumber,
  size,
  width,
  highlights,
  scroller,
}: {
  pageNumber: number
  size: PageSize
  width: number
  highlights: readonly Region[]
  scroller: RefObject<HTMLDivElement | null>
}) {
  const element = useRef<HTMLElement>(null)
  const nearby = useIsNearby(element, scroller)
  const boxes = highlightBoxes(highlights, pageNumber, size)
  // Set once the canvas has drawn; a zoom keeps the old canvas until the new one is ready.
  const [renderedWidth, setRenderedWidth] = useState<number | null>(null)
  const rendered = renderedWidth !== null

  return (
    <section
      ref={element}
      data-page={pageNumber}
      data-rendered={rendered}
      aria-label={strings.viewer.page(pageNumber)}
      className={`relative shrink-0 shadow-md ${rendered ? 'bg-white' : 'animate-pulse bg-slate-100'}`}
      style={{ width, aspectRatio: `${size.width} / ${size.height}` }}
    >
      {nearby && (
        <Page
          pageNumber={pageNumber}
          width={width}
          renderAnnotationLayer={false}
          loading={null}
          onRenderSuccess={() => setRenderedWidth(width)}
        />
      )}
      {boxes.length > 0 && (
        <div className="pointer-events-none absolute inset-0 z-10">
          {boxes.map((box, index) => (
            <div
              key={index}
              data-highlight
              data-testid="citation-highlight"
              title={strings.viewer.citedPassage}
              className="absolute rounded-sm bg-amber-300/40 mix-blend-multiply outline outline-amber-500/60"
              style={{
                left: `${box.left * 100}%`,
                top: `${box.top * 100}%`,
                width: `${box.width * 100}%`,
                height: `${box.height * 100}%`,
              }}
            />
          ))}
        </div>
      )}
    </section>
  )
}

function ToolbarButton({
  label,
  disabled,
  onClick,
  children,
}: {
  label: string
  disabled: boolean
  onClick: () => void
  children: string
}) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      disabled={disabled}
      onClick={onClick}
      className="h-8 w-8 rounded-md border border-slate-300 bg-white text-lg leading-none text-slate-700 hover:bg-slate-50 disabled:cursor-not-allowed disabled:text-slate-300"
    >
      {children}
    </button>
  )
}

/**
 * Keeps what the reader looks at in view when zooming: call the returned function before changing the
 * zoom, and once the pages have their new `pageWidth` the point that was at the centre of the scroller
 * is moved back there (as a fraction of the content, which scales with the pages).
 */
function useZoomAnchor(scroller: RefObject<HTMLElement | null>, pageWidth: number) {
  const anchor = useRef<{ x: number; y: number } | null>(null)
  useLayoutEffect(() => {
    const element = scroller.current
    if (!element || anchor.current === null) return
    element.scrollTo({
      left: anchor.current.x * element.scrollWidth - element.clientWidth / 2,
      top: anchor.current.y * element.scrollHeight - element.clientHeight / 2,
    })
    anchor.current = null
  }, [scroller, pageWidth])
  return () => {
    const element = scroller.current
    if (!element || element.scrollHeight === 0) return
    anchor.current = {
      x: (element.scrollLeft + element.clientWidth / 2) / element.scrollWidth,
      y: (element.scrollTop + element.clientHeight / 2) / element.scrollHeight,
    }
  }
}

/** Width used until the element can be measured (jsdom has no layout). */
const unmeasuredWidth = 800

/** The element's inner width, kept up to date as it is resized. */
function useElementWidth(ref: RefObject<HTMLElement | null>) {
  const [width, setWidth] = useState(unmeasuredWidth)
  useLayoutEffect(() => {
    const element = ref.current
    if (!element) return
    // Measured before the pages are laid out, so scrolling to a page lands where it should.
    setWidth(element.clientWidth || unmeasuredWidth)
    if (typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(([entry]) => {
      if (entry.contentRect.width > 0) setWidth(entry.contentRect.width)
    })
    observer.observe(element)
    return () => observer.disconnect()
  }, [ref])
  return width
}

/** How far beyond the visible part pages are rendered ahead, so a fast scroll does not outrun pdf.js. */
const prefetchMargin = '300% 0px'

/**
 * Whether the element is within three screens' height of the scroller's visible part. It stays true once it
 * is, so a rendered page is not thrown away. Without IntersectionObserver (jsdom) everything is nearby.
 */
function useIsNearby(ref: RefObject<HTMLElement | null>, root: RefObject<HTMLElement | null>) {
  const [nearby, setNearby] = useState(typeof IntersectionObserver === 'undefined')
  useEffect(() => {
    const element = ref.current
    if (nearby || !element || typeof IntersectionObserver === 'undefined') return
    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) setNearby(true)
      },
      { root: root.current, rootMargin: prefetchMargin },
    )
    observer.observe(element)
    return () => observer.disconnect()
  }, [ref, root, nearby])
  return nearby
}
