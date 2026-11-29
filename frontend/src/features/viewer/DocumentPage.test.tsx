import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import { readyDocument, stubDocument, stubDocuments } from '../../test/documentHandlers'
import { stubPdf } from '../../test/reactPdfStub'
import { renderApp } from '../../test/renderApp'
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
    stubDocument([readyDocument])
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

  it('says when the file cannot be shown', async () => {
    stubPdf.fail = true
    renderApp(`/documents/${readyDocument.id}`)

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dokument se nepodařilo zobrazit. Můžete si ho stáhnout.',
    )
  })
})
