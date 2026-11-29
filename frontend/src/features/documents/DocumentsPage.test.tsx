import { screen, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import {
  failedDocument,
  readyDocument,
  stubDocuments,
  wordDocument,
} from '../../test/documentHandlers'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'

describe('DocumentsPage', () => {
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

  it('says a Word document was converted to PDF, which is what visitors download', async () => {
    stubAuth({ loggedInAs: null })
    stubDocuments([wordDocument])

    renderApp('/documents')

    const row = within((await screen.findByText('Grafy.docx')).closest('tr')!)
    expect(row.getByText('Word (převedeno do PDF)')).toBeInTheDocument()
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
})
