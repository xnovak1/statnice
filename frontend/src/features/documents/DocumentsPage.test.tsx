import { screen, waitFor, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import {
  failedDocument,
  htmlDocument,
  readyDocument,
  stubDocuments,
  wordDocument,
} from '../../test/documentHandlers'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'
import { algebra, graphs, logic, stubTopics } from '../../test/topicHandlers'
import userEvent from '@testing-library/user-event'

describe('DocumentsPage', () => {
  beforeEach(() => {
    stubTopics([algebra, graphs, logic])
  })

  it('lists every document with its format and status for visitors', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([readyDocument, failedDocument])

    renderApp('/documents')

    expect(screen.getByRole('heading', { level: 1, name: 'Dokumenty' })).toBeInTheDocument()
    const rows = await screen.findAllByRole('row')
    const ready = within(rows[1])
    expect(ready.getByText('Lineární algebra.pdf')).toBeInTheDocument()
    expect(ready.getByText('PDF')).toBeInTheDocument()
    expect(ready.getByText('Připraveno')).toBeInTheDocument()
    expect(within(rows[2]).getByText('Chyba zpracování')).toBeInTheDocument()
  })

  it('offers visitors no way to delete a document', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([readyDocument])

    renderApp('/documents')

    await screen.findByText('Lineární algebra.pdf')
    expect(screen.queryByRole('button', { name: /Smazat/ })).not.toBeInTheDocument()
  })

  it('says a Word document was converted to PDF, which is what visitors download', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([wordDocument])

    renderApp('/documents')

    const row = within((await screen.findByText('Grafy.docx')).closest('tr')!)
    expect(row.getByText('Word (převedeno do PDF)')).toBeInTheDocument()
  })

  it('lists an HTML document as HTML, downloadable like any other', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([htmlDocument])

    renderApp('/documents')

    const row = within((await screen.findByText('Grafy.html')).closest('tr')!)
    expect(row.getByText('HTML')).toBeInTheDocument()
    expect(row.getByRole('link', { name: 'Stáhnout Grafy.html' })).toHaveAttribute(
      'href',
      `/api/documents/${htmlDocument.id}/file`,
    )
  })

  it('offers each document for download from the API', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([readyDocument])

    renderApp('/documents')

    const link = await screen.findByRole('link', { name: 'Stáhnout Lineární algebra.pdf' })
    expect(link).toHaveAttribute('href', `/api/documents/${readyDocument.id}/file`)
  })

  it('says when there are no documents yet', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([])

    renderApp('/documents')

    expect(await screen.findByText('Zatím nejsou nahrané žádné dokumenty.')).toBeInTheDocument()
  })

  it('tells the user when the list cannot be loaded', async () => {
    stubAuth({ loggedInAs: null })
    server.use(http.get('/api/documents', () => new HttpResponse(null, { status: 500 })))

    renderApp('/documents')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Seznam dokumentů se nepodařilo načíst.',
    )
  })

  it('is reachable from the navigation', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([])

    renderApp('/')

    expect(screen.getByRole('link', { name: 'Dokumenty' })).toHaveAttribute('href', '/documents')
  })

  it("shows each document's exam topics", async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([wordDocument, failedDocument])

    renderApp('/documents')

    const word = within((await screen.findByText('Grafy.docx')).closest('tr')!)
    expect(word.getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'Algebra',
      'Grafy',
    ])
    const failed = within(screen.getByText('Sken přednášky.pdf').closest('tr')!)
    expect(failed.getByText('Bez tématu')).toBeInTheDocument()
  })

  it('filters the list by one exam topic and keeps the filter in the address', async () => {
    stubAuth({ loggedInAs: null })
    const requested = stubDocuments([readyDocument, wordDocument, failedDocument])
    const user = userEvent.setup()
    const { router } = renderApp('/documents')
    await screen.findByText('Sken přednášky.pdf')

    await user.selectOptions(screen.getByLabelText('Téma'), 'Grafy')

    await waitFor(() => expect(screen.queryByText('Lineární algebra.pdf')).not.toBeInTheDocument())
    expect(screen.getByText('Grafy.docx')).toBeInTheDocument()
    expect(screen.queryByText('Sken přednášky.pdf')).not.toBeInTheDocument()
    expect(router.state.location.search).toBe(`?topic=${graphs.id}`)
    expect(requested).toContain(graphs.id)

    await user.selectOptions(screen.getByLabelText('Téma'), 'Všechna témata')

    expect(await screen.findByText('Sken přednášky.pdf')).toBeInTheDocument()
    expect(router.state.location.search).toBe('')
  })

  it('opens with the topic from the address selected', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([readyDocument, wordDocument, failedDocument])

    renderApp(`/documents?topic=${algebra.id}`)

    expect(await screen.findByText('Grafy.docx')).toBeInTheDocument()
    expect(screen.queryByText('Sken přednášky.pdf')).not.toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('Téma')).toHaveValue(algebra.id))
  })

  it('says when a topic has no documents', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([readyDocument])

    renderApp(`/documents?topic=${logic.id}`)

    expect(
      await screen.findByText('K tomuto tématu zatím nejsou žádné dokumenty.'),
    ).toBeInTheDocument()
  })
})
