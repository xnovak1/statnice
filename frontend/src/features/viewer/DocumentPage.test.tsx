import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import {
  failedDocument,
  graphsHtml,
  htmlDocument,
  readyDocument,
  stubDocument,
  stubDocuments,
  stubHtmlFile,
  uploadedDocument,
} from '../../test/documentHandlers'
import { stubPdf } from '../../test/reactPdfStub'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'
import { stubTopics } from '../../test/topicHandlers'

vi.mock('react-pdf', () => import('../../test/reactPdfStub'))

const pageSection = (n: number) => screen.getByRole('region', { name: `Strana ${n}` })
const renderedWidth = (n: number) =>
  Number(within(pageSection(n)).getByTestId('pdf-page').getAttribute('data-width'))

describe('DocumentPage', () => {
  beforeEach(() => {
    stubPdf.reset()
    stubAuth({ loggedInAs: null })
    stubTopics([])
    stubDocument([readyDocument, htmlDocument])
  })

  it('opens a document from the public list in the viewer', async () => {
    stubDocuments([readyDocument])
    renderApp('/documents')

    await userEvent.click(await screen.findByRole('link', { name: 'Lineární algebra.pdf' }))

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Lineární algebra.pdf' }),
    ).toBeInTheDocument()
    expect(await screen.findByRole('region', { name: 'Strana 3' })).toBeInTheDocument()
    expect(within(pageSection(1)).getByTestId('pdf-page')).toHaveAttribute('data-page-number', '1')
    expect(stubPdf.opened).toEqual([`/api/documents/${readyDocument.id}/file`])
    expect(screen.getByRole('link', { name: 'Stáhnout Lineární algebra.pdf' })).toHaveAttribute(
      'href',
      `/api/documents/${readyDocument.id}/file`,
    )
  })

  it('scrolls to the page given in the address', async () => {
    const scrolled: Element[] = []
    vi.spyOn(Element.prototype, 'scrollIntoView').mockImplementation(function (this: Element) {
      scrolled.push(this)
    })
    renderApp(`/documents/${readyDocument.id}?page=2`)

    await screen.findByRole('region', { name: 'Strana 2' })

    await waitFor(() => expect(scrolled).toContain(pageSection(2)))
  })

  it('zooms the pages in and out', async () => {
    renderApp(`/documents/${readyDocument.id}`)
    await screen.findByRole('region', { name: 'Strana 1' })
    const initial = renderedWidth(1)

    await userEvent.click(screen.getByRole('button', { name: 'Přiblížit' }))
    expect(renderedWidth(1)).toBeGreaterThan(initial)

    await userEvent.click(screen.getByRole('button', { name: 'Oddálit' }))
    await userEvent.click(screen.getByRole('button', { name: 'Oddálit' }))
    expect(renderedWidth(1)).toBeLessThan(initial)
  })

  it('shows a placeholder for a page until its canvas is rendered', async () => {
    stubPdf.renderPages = false
    renderApp(`/documents/${readyDocument.id}`)
    await screen.findByRole('region', { name: 'Strana 1' })

    expect(pageSection(1)).toHaveAttribute('data-rendered', 'false')

    stubPdf.finishRendering()

    await waitFor(() => expect(pageSection(1)).toHaveAttribute('data-rendered', 'true'))
  })

  it('sizes each page by its own proportions', async () => {
    stubPdf.pages = [
      { width: 595, height: 842 },
      { width: 842, height: 595 },
    ]
    renderApp(`/documents/${readyDocument.id}`)

    await screen.findByRole('region', { name: 'Strana 2' })

    expect(pageSection(1).style.aspectRatio).toBe('595 / 842')
    expect(pageSection(2).style.aspectRatio).toBe('842 / 595')
  })

  it('says the document was deleted when it no longer exists, without opening the viewer', async () => {
    renderApp('/documents/0198c3a4-0000-7000-8000-0000000000aa?page=2')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Tento dokument byl smazán, a proto ho už nelze zobrazit.',
    )
    expect(stubPdf.opened).toEqual([])
  })

  it('says a document still processing cannot be shown yet, without opening its file', async () => {
    stubDocument([uploadedDocument])
    renderApp(`/documents/${uploadedDocument.id}`)

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Tento dokument se ještě zpracovává, a proto ho zatím nelze zobrazit.',
    )
    expect(stubPdf.opened).toEqual([])
    expect(screen.queryByRole('link', { name: /Stáhnout/ })).not.toBeInTheDocument()
  })

  it('opens a document being re-indexed, whose stored file is still there', async () => {
    stubDocument([{ ...readyDocument, status: 'processing', processedWith: null }])
    renderApp(`/documents/${readyDocument.id}`)

    expect(await screen.findByRole('region', { name: 'Strana 1' })).toBeInTheDocument()
    expect(stubPdf.opened).toEqual([`/api/documents/${readyDocument.id}/file`])
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('says a document whose processing failed cannot be shown', async () => {
    stubDocument([failedDocument])
    renderApp(`/documents/${failedDocument.id}`)

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Tento dokument se nepodařilo zpracovat, a proto ho nelze zobrazit.',
    )
    expect(stubPdf.opened).toEqual([])
    expect(screen.queryByRole('link', { name: /Stáhnout/ })).not.toBeInTheDocument()
  })

  it('says when the file cannot be shown', async () => {
    stubPdf.fail = true
    renderApp(`/documents/${readyDocument.id}`)

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dokument se nepodařilo zobrazit. Můžete si ho stáhnout.',
    )
  })

  it('shows an HTML document in a sandboxed frame where its scripts cannot run', async () => {
    stubHtmlFile(graphsHtml)
    renderApp(`/documents/${htmlDocument.id}`)

    const frame = await screen.findByTitle('Grafy.html')

    // jsdom does not render srcdoc, so the browser test checks what the frame shows.
    await waitFor(() => expect(frame).toHaveAttribute('srcdoc', graphsHtml))
    expect(frame.tagName).toBe('IFRAME')
    expect(frame.getAttribute('sandbox')?.split(' ')).toEqual(['allow-same-origin'])
    expect(stubPdf.opened).toEqual([])
    expect(screen.getByRole('link', { name: 'Stáhnout Grafy.html' })).toHaveAttribute(
      'href',
      `/api/documents/${htmlDocument.id}/file`,
    )
  })

  it('says when an HTML document cannot be loaded', async () => {
    server.use(http.get('/api/documents/:id/file', () => new HttpResponse(null, { status: 500 })))
    renderApp(`/documents/${htmlDocument.id}`)

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dokument se nepodařilo zobrazit. Můžete si ho stáhnout.',
    )
  })
})
