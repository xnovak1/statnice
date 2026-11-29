import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import { failedDocument, readyDocument, stubAdminDocuments } from '../../test/documentHandlers'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'

const pdf = () => new File(['%PDF-1.7'], 'Grafy.pdf', { type: 'application/pdf' })

async function upload(file: File) {
  const user = userEvent.setup({ applyAccept: false })
  await user.upload(await screen.findByLabelText('Soubor PDF nebo Word'), file)
  await user.click(screen.getByRole('button', { name: 'Nahrát' }))
}

function rowOf(name: string) {
  return within(screen.getByRole('cell', { name }).closest('tr')!)
}

describe('AdminDocumentsPage', () => {
  it('shows each document with its status, what it was processed with, and why it failed', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([readyDocument, failedDocument])

    renderApp('/admin')

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Správa dokumentů' }),
    ).toBeInTheDocument()
    await screen.findByRole('cell', { name: 'Lineární algebra.pdf' })
    const ready = rowOf('Lineární algebra.pdf')
    expect(ready.getByText('Připraveno')).toBeInTheDocument()
    expect(
      ready.getByText('openai/text-embedding-3-small, 512 tokenů, překryv 64'),
    ).toBeInTheDocument()
    const failed = rowOf('Sken přednášky.pdf')
    expect(failed.getByText('Chyba zpracování')).toBeInTheDocument()
    expect(
      failed.getByText(
        'PDF neobsahuje text, který by šlo přečíst (např. sken). Nahrajte PDF s textovou vrstvou.',
      ),
    ).toBeInTheDocument()
  })

  it('uploads a PDF and shows it in the list', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const uploads = stubAdminDocuments([readyDocument])
    renderApp('/admin')

    await upload(pdf())

    await screen.findByRole('cell', { name: 'Grafy.pdf' })
    expect(rowOf('Grafy.pdf').getByText('Připraveno')).toBeInTheDocument()
    expect(uploads).toEqual([{ type: 'application/pdf', content: '%PDF-1.7' }])
    expect(screen.getByRole('status')).toHaveTextContent('Dokument Grafy.pdf byl nahrán.')
  })

  it('lets the admin choose PDF and Word files', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([])
    renderApp('/admin')

    const input = await screen.findByLabelText('Soubor PDF nebo Word')

    expect(input.getAttribute('accept')?.split(',')).toEqual(
      expect.arrayContaining(['.pdf', '.doc', '.docx']),
    )
  })

  it.each([
    [
      400,
      { code: 'unsupportedFileType' },
      'Tento typ souboru není podporován. Nahrajte soubor PDF nebo Word (.doc, .docx).',
    ],
    [400, { code: 'invalidPdf' }, 'Soubor není platné PDF.'],
    [
      400,
      { code: 'invalidWord' },
      'Soubor není platný dokument Word, nebo je poškozený. Uložte ho ve Wordu znovu a nahrajte ho.',
    ],
    [
      503,
      { code: 'conversionFailed' },
      'Dokument Word se nepodařilo převést do PDF. Zkuste to prosím znovu později.',
    ],
    [
      413,
      { code: 'fileTooLarge', maxFileSizeBytes: 50 * 1024 * 1024 },
      'Soubor je příliš velký. Největší povolená velikost je 50 MB.',
    ],
    [413, {}, 'Soubor je příliš velký.'],
    [500, {}, 'Nahrání se nezdařilo. Zkuste to prosím znovu.'],
  ])('explains a rejected upload (%i %o) in Czech', async (status, body, message) => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([], () => ({ status, body: { status, ...body } }))
    renderApp('/admin')

    await upload(pdf())

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
  })

  it('tells the admin when the list cannot be loaded', async () => {
    stubAuth({ loggedInAs: 'admin' })
    server.use(http.get('/api/admin/documents', () => new HttpResponse(null, { status: 500 })))

    renderApp('/admin')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Seznam dokumentů se nepodařilo načíst.',
    )
  })

  it('is linked from the navigation only for the admin', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([])

    renderApp('/documents')

    await waitFor(() =>
      expect(screen.getByRole('link', { name: 'Správa' })).toHaveAttribute('href', '/admin'),
    )
  })
})
