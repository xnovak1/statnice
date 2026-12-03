import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import {
  failedDocument,
  outdatedDocument,
  readyDocument,
  stubAdminDocuments,
  uploadedDocument,
} from '../../test/documentHandlers'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'
import { algebra, graphs, logic, stubTopics } from '../../test/topicHandlers'

const pdf = () => new File(['%PDF-1.7'], 'Grafy.pdf', { type: 'application/pdf' })

async function upload(file: File) {
  const user = userEvent.setup({ applyAccept: false })
  await user.upload(await screen.findByLabelText('Soubor PDF, HTML nebo Word'), file)
  await user.click(screen.getByRole('button', { name: 'Nahrát' }))
}

function rowOf(name: string) {
  return within(screen.getByRole('cell', { name }).closest('tr')!)
}

describe('AdminDocumentsPage', () => {
  beforeEach(() => {
    stubTopics([algebra, graphs, logic])
  })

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

  it('explains why an HTML document without text failed', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([
      { ...failedDocument, name: 'Prázdná.html', originalFormat: 'html', format: 'html' },
    ])

    renderApp('/admin')

    await screen.findByRole('cell', { name: 'Prázdná.html' })
    expect(
      rowOf('Prázdná.html').getByText(
        'Stránka HTML neobsahuje žádný text. Nahrajte stránku s textem.',
      ),
    ).toBeInTheDocument()
  })

  it('uploads a PDF, shows it in the list as processing and resets the form for the next upload', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const { uploads } = stubAdminDocuments([readyDocument])
    renderApp('/admin')

    await upload(pdf())

    await screen.findByRole('cell', { name: 'Grafy.pdf' })
    expect(rowOf('Grafy.pdf').getByText('Zpracovává se')).toBeInTheDocument()
    expect(uploads).toEqual([{ type: 'application/pdf', content: '%PDF-1.7', topicIds: [] }])
    expect(screen.getByRole('status')).toHaveTextContent(
      'Dokument Grafy.pdf byl nahrán a zpracovává se. Můžete nahrát další.',
    )
    expect(
      screen.getByLabelText<HTMLInputElement>('Soubor PDF, HTML nebo Word').files,
    ).toHaveLength(0)
    expect(screen.getByRole('button', { name: 'Nahrát' })).toBeDisabled()

    await upload(new File(['%PDF-1.7 second'], 'Matice.pdf', { type: 'application/pdf' }))

    await waitFor(() => expect(uploads).toHaveLength(2))
  })

  describe('while a document is processing', () => {
    beforeEach(() => {
      vi.useFakeTimers({ shouldAdvanceTime: true })
    })

    afterEach(() => {
      vi.useRealTimers()
    })

    it('refreshes the list every 2 seconds until no document is processing, then stops', async () => {
      stubAuth({ loggedInAs: 'admin' })
      const processing = { ...uploadedDocument, status: 'processing' as const }
      const { listRequests, finishProcessing } = stubAdminDocuments([processing, readyDocument])
      renderApp('/admin')
      await screen.findByRole('cell', { name: 'Grafy.pdf' })
      expect(rowOf('Grafy.pdf').getByText('Zpracovává se')).toBeInTheDocument()

      const before = listRequests()
      await vi.advanceTimersByTimeAsync(2000)
      await waitFor(() => expect(listRequests()).toBe(before + 1))

      finishProcessing(processing.id, {
        status: 'ready',
        processedWith: readyDocument.processedWith,
      })
      await vi.advanceTimersByTimeAsync(2000)
      expect(await rowOf('Grafy.pdf').findByText('Připraveno')).toBeInTheDocument()

      const afterReady = listRequests()
      await vi.advanceTimersByTimeAsync(10_000)
      expect(listRequests()).toBe(afterReady)
    })

    it('does not refresh the list when no document is processing', async () => {
      stubAuth({ loggedInAs: 'admin' })
      const { listRequests } = stubAdminDocuments([readyDocument, failedDocument])
      renderApp('/admin')
      await screen.findByRole('cell', { name: 'Lineární algebra.pdf' })

      const loaded = listRequests()
      await vi.advanceTimersByTimeAsync(10_000)

      expect(listRequests()).toBe(loaded)
    })
  })

  it.each([
    ['invalidPdf', 'pdf', 'Soubor není platné PDF. Nahrajte ho znovu jako platné PDF.'],
    [
      'invalidHtml',
      'html',
      'Soubor není platná webová stránka HTML. Uložte ji z prohlížeče jako HTML a nahrajte ji znovu.',
    ],
    [
      'invalidWord',
      'word',
      'Soubor není platný dokument Word, nebo je poškozený. Uložte ho ve Wordu znovu a nahrajte ho.',
    ],
    [
      'conversionFailed',
      'word',
      'Dokument Word se nepodařilo převést do PDF ani po několika pokusech. Smažte ho a nahrajte ho prosím znovu později.',
    ],
    [
      'embeddingFailed',
      'pdf',
      'Dokument se nepodařilo připravit pro vyhledávání ani po několika pokusech (chyba poskytovatele AI). Smažte ho a nahrajte ho prosím znovu později.',
    ],
    [
      'processingFailed',
      'pdf',
      'Zpracování dokumentu se nepodařilo ani po několika pokusech. Smažte ho a nahrajte ho prosím znovu.',
    ],
  ] as const)(
    'explains a document that failed processing with %s in Czech',
    async (failure, originalFormat, message) => {
      stubAuth({ loggedInAs: 'admin' })
      stubAdminDocuments([{ ...failedDocument, originalFormat, failure }])

      renderApp('/admin')

      await screen.findByRole('cell', { name: failedDocument.name })
      expect(rowOf(failedDocument.name).getByText(message)).toBeInTheDocument()
    },
  )

  it('lets the admin choose PDF, HTML and Word files', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([])
    renderApp('/admin')

    const input = await screen.findByLabelText('Soubor PDF, HTML nebo Word')

    expect(input.getAttribute('accept')?.split(',')).toEqual(
      expect.arrayContaining(['.pdf', '.html', '.htm', 'text/html', '.doc', '.docx']),
    )
  })

  it.each([
    [
      400,
      { code: 'unsupportedFileType' },
      'Tento typ souboru není podporován. Nahrajte soubor PDF, HTML (.html, .htm) nebo Word (.doc, .docx).',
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

  it('uploads a document with the topics the admin chose', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const { uploads } = stubAdminDocuments([])
    const user = userEvent.setup({ applyAccept: false })
    renderApp('/admin')

    const topics = await screen.findByRole('group', { name: 'Témata dokumentu' })
    await user.click(await within(topics).findByRole('checkbox', { name: 'Logika' }))
    await user.click(within(topics).getByRole('checkbox', { name: 'Algebra' }))
    await upload(pdf())

    await screen.findByRole('cell', { name: 'Grafy.pdf' })
    expect(uploads.map((u) => u.topicIds)).toEqual([[logic.id, algebra.id]])
    expect(
      rowOf('Grafy.pdf')
        .getAllByRole('listitem')
        .map((item) => item.textContent),
    ).toEqual(['Algebra', 'Logika'])
    expect(within(topics).getByRole('checkbox', { name: 'Logika' })).not.toBeChecked()
  })

  it('points the admin to the topics page when there are no topics yet', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubTopics([])
    stubAdminDocuments([])

    renderApp('/admin')

    const link = await screen.findByRole('link', { name: 'Vytvořte je na stránce Témata.' })
    expect(link).toHaveAttribute('href', '/admin/topics')
  })

  it('explains an upload rejected because a chosen topic was deleted meanwhile', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([], () => ({ status: 400, body: { status: 400, code: 'unknownTopic' } }))
    renderApp('/admin')

    await upload(pdf())

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Některé z vybraných témat mezitím někdo smazal. Vyberte témata znovu.',
    )
  })

  it("shows each document's topics", async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([readyDocument, failedDocument])

    renderApp('/admin')

    await screen.findByRole('cell', { name: 'Lineární algebra.pdf' })
    expect(rowOf('Lineární algebra.pdf').getByRole('listitem')).toHaveTextContent('Algebra')
    expect(rowOf('Sken přednášky.pdf').getByText('Bez tématu')).toBeInTheDocument()
  })

  it("changes a document's topics", async () => {
    stubAuth({ loggedInAs: 'admin' })
    const { topicChanges } = stubAdminDocuments([readyDocument])
    const user = userEvent.setup()
    renderApp('/admin')

    await user.click(
      await screen.findByRole('button', { name: 'Upravit témata dokumentu Lineární algebra.pdf' }),
    )
    const editor = screen.getByRole('group', { name: 'Témata dokumentu Lineární algebra.pdf' })
    expect(within(editor).getByRole('checkbox', { name: 'Algebra' })).toBeChecked()
    await user.click(within(editor).getByRole('checkbox', { name: 'Algebra' }))
    await user.click(within(editor).getByRole('checkbox', { name: 'Grafy' }))
    await user.click(screen.getByRole('button', { name: 'Uložit témata' }))

    await waitFor(() =>
      expect(rowOf('Lineární algebra.pdf').getByRole('listitem')).toHaveTextContent('Grafy'),
    )
    expect(topicChanges).toEqual([{ documentId: readyDocument.id, topicIds: [graphs.id] }])
    expect(screen.queryByRole('button', { name: 'Uložit témata' })).not.toBeInTheDocument()
  })

  it('cancels changing the topics', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const { topicChanges } = stubAdminDocuments([readyDocument])
    const user = userEvent.setup()
    renderApp('/admin')

    await user.click(
      await screen.findByRole('button', { name: 'Upravit témata dokumentu Lineární algebra.pdf' }),
    )
    const editor = screen.getByRole('group', { name: 'Témata dokumentu Lineární algebra.pdf' })
    await user.click(within(editor).getByRole('checkbox', { name: 'Grafy' }))
    await user.click(screen.getByRole('button', { name: 'Zrušit' }))

    expect(rowOf('Lineární algebra.pdf').getByRole('listitem')).toHaveTextContent('Algebra')
    expect(topicChanges).toEqual([])
  })

  it('deletes a document after the admin confirms in a dialog', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const { deleted } = stubAdminDocuments([readyDocument, failedDocument])
    const user = userEvent.setup()
    renderApp('/admin')

    await user.click(
      await screen.findByRole('button', { name: 'Smazat dokument Lineární algebra.pdf' }),
    )
    const dialog = screen.getByRole('alertdialog', { name: 'Smazat dokument?' })
    expect(dialog).toHaveTextContent('Lineární algebra.pdf')
    expect(dialog).toHaveTextContent(/Asistent ho už nebude používat ani citovat/)
    expect(deleted).toEqual([])
    await user.click(within(dialog).getByRole('button', { name: 'Ano, smazat' }))

    await waitFor(() =>
      expect(screen.queryByRole('cell', { name: 'Lineární algebra.pdf' })).not.toBeInTheDocument(),
    )
    expect(deleted).toEqual([readyDocument.id])
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent(
      'Dokument Lineární algebra.pdf byl smazán.',
    )
    expect(screen.getByRole('cell', { name: 'Sken přednášky.pdf' })).toBeInTheDocument()
  })

  it('keeps the document when the admin cancels the delete', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const { deleted } = stubAdminDocuments([readyDocument])
    const user = userEvent.setup()
    renderApp('/admin')

    await user.click(
      await screen.findByRole('button', { name: 'Smazat dokument Lineární algebra.pdf' }),
    )
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Zrušit' }),
    )

    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(screen.getByRole('cell', { name: 'Lineární algebra.pdf' })).toBeInTheDocument()
    expect(deleted).toEqual([])
  })

  it('says when the delete fails, keeping the dialog open', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([readyDocument])
    server.use(
      http.delete('/api/admin/documents/:id', () => new HttpResponse(null, { status: 500 })),
    )
    const user = userEvent.setup()
    renderApp('/admin')

    await user.click(
      await screen.findByRole('button', { name: 'Smazat dokument Lineární algebra.pdf' }),
    )
    const dialog = screen.getByRole('alertdialog')
    await user.click(within(dialog).getByRole('button', { name: 'Ano, smazat' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      'Dokument se nepodařilo smazat. Zkuste to prosím znovu.',
    )
  })

  it('marks outdated documents and offers to re-index them', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([readyDocument, outdatedDocument, failedDocument])
    renderApp('/admin')

    await screen.findByRole('cell', { name: 'Statistika.pdf' })

    expect(rowOf('Statistika.pdf').getByText('Zastaralé')).toBeInTheDocument()
    expect(rowOf('Lineární algebra.pdf').queryByText('Zastaralé')).not.toBeInTheDocument()
    expect(rowOf('Sken přednášky.pdf').queryByText('Zastaralé')).not.toBeInTheDocument()
    const notice = screen.getByRole('region', { name: 'Zastaralé dokumenty' })
    expect(notice).toHaveTextContent(
      '1 dokument byl zpracován s jiným nastavením (model embeddingů, délka nebo překryv pasáží), než je nyní.',
    )
    expect(within(notice).getByRole('button', { name: 'Přeindexovat' })).toBeEnabled()
  })

  it('offers no re-index when no document is outdated', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([readyDocument, failedDocument])
    renderApp('/admin')

    await screen.findByRole('cell', { name: 'Lineární algebra.pdf' })

    expect(screen.queryByRole('region', { name: 'Zastaralé dokumenty' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Přeindexovat' })).not.toBeInTheDocument()
  })

  describe('when re-indexing', () => {
    beforeEach(() => {
      vi.useFakeTimers({ shouldAdvanceTime: true })
    })

    afterEach(() => {
      vi.useRealTimers()
    })

    it('queues the outdated documents, shows how many and refreshes them until they are rebuilt', async () => {
      stubAuth({ loggedInAs: 'admin' })
      const logic = {
        ...outdatedDocument,
        id: '0198c3a4-0000-7000-8000-000000000005',
        name: 'Logika.pdf',
      }
      const { reindexRequests, finishProcessing } = stubAdminDocuments([
        readyDocument,
        outdatedDocument,
        logic,
      ])
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
      renderApp('/admin')

      const notice = await screen.findByRole('region', { name: 'Zastaralé dokumenty' })
      expect(notice).toHaveTextContent(/^Zastaralé dokumenty2 dokumenty byly zpracovány/)
      await user.click(within(notice).getByRole('button', { name: 'Přeindexovat' }))

      expect(await screen.findByRole('status')).toHaveTextContent(
        'K přeindexování zařazeny 2 dokumenty. Zpracují se na pozadí, seznam se sám obnovuje.',
      )
      expect(reindexRequests()).toBe(1)
      expect(await rowOf('Statistika.pdf').findByText('Zpracovává se')).toBeInTheDocument()
      expect(rowOf('Logika.pdf').getByText('Zpracovává se')).toBeInTheDocument()
      expect(screen.queryByText('Zastaralé')).not.toBeInTheDocument()

      for (const document of [outdatedDocument, logic]) {
        finishProcessing(document.id, {
          status: 'ready',
          processedWith: readyDocument.processedWith,
        })
      }
      await vi.advanceTimersByTimeAsync(2000)
      expect(await rowOf('Statistika.pdf').findByText('Připraveno')).toBeInTheDocument()
      expect(rowOf('Statistika.pdf').getByText(/512 tokenů/)).toBeInTheDocument()
    })
  })

  it('says when no document needed re-indexing any more', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([outdatedDocument])
    server.use(
      http.post('/api/admin/documents/reindex', () =>
        HttpResponse.json({ queued: 0 }, { status: 202 }),
      ),
    )
    const user = userEvent.setup()
    renderApp('/admin')

    await user.click(await screen.findByRole('button', { name: 'Přeindexovat' }))

    expect(await screen.findByRole('status')).toHaveTextContent(
      'Žádný dokument už není potřeba přeindexovat.',
    )
  })

  it('says when re-indexing fails', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([outdatedDocument])
    server.use(
      http.post('/api/admin/documents/reindex', () => new HttpResponse(null, { status: 500 })),
    )
    const user = userEvent.setup()
    renderApp('/admin')

    await user.click(await screen.findByRole('button', { name: 'Přeindexovat' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Přeindexování se nezdařilo. Zkuste to prosím znovu.',
    )
  })

  it('explains a document whose file could not be read when re-indexing', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubAdminDocuments([{ ...failedDocument, failure: 'fileUnavailable' }])
    renderApp('/admin')

    expect(
      await screen.findByText(
        'Uložený soubor se nepodařilo přečíst, a tak ho nešlo přeindexovat. Smažte dokument a nahrajte ho znovu.',
      ),
    ).toBeInTheDocument()
  })
})
