import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import {
  citations,
  delta,
  done,
  matrixCitation,
  providerError,
  stubAnswer,
  stubAnswerFailure,
  treesCitation,
} from '../../test/chatHandlers'
import {
  graphsHtml,
  htmlDocument,
  readyDocument,
  stubDocument,
  stubHtmlFile,
} from '../../test/documentHandlers'
import { decodeSolution } from '../../test/captchaHandlers'
import { stubPdf } from '../../test/reactPdfStub'
import { renderApp } from '../../test/renderApp'
import { algebra, graphs, stubTopics } from '../../test/topicHandlers'

vi.mock('react-pdf', () => import('../../test/reactPdfStub'))

async function ask(question: string) {
  const user = userEvent.setup()
  await user.type(screen.getByLabelText('Vaše otázka'), question)
  await user.click(screen.getByRole('button', { name: 'Zeptat se' }))
}

const answer = () => screen.getByRole('article', { name: 'Odpověď' })

const topicSelect = () => screen.getByRole('combobox', { name: 'Téma' })

describe('ChatPage', () => {
  beforeEach(() => {
    stubTopics([algebra, graphs])
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('searches all topics by default', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/')

    expect(topicSelect()).toHaveTextContent('Všechna témata')
    await ask('Co je matice?')

    await waitFor(() => expect(stream.questions).toEqual(['Co je matice?']))
    expect(stream.topicIds).toEqual([null])
  })

  it('limits the question to the chosen topic', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/')
    const user = userEvent.setup()

    await user.click(topicSelect())
    expect(await screen.findByRole('option', { name: 'Všechna témata' })).toBeInTheDocument()
    await user.click(screen.getByRole('option', { name: 'Grafy' }))
    expect(topicSelect()).toHaveTextContent('Grafy')
    await ask('Co je graf?')

    await waitFor(() => expect(stream.topicIds).toEqual([graphs.id]))

    await user.click(topicSelect())
    await user.click(await screen.findByRole('option', { name: 'Všechna témata' }))
    await ask('Co je matice?')

    await waitFor(() => expect(stream.topicIds).toEqual([graphs.id, null]))
  })

  it('says when the chosen topic no longer exists', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswerFailure(400, { title: 'No such topic', status: 400, code: 'unknownTopic' })
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Zvolené téma už neexistuje. Vyberte prosím jiné.',
    )
  })

  it('shows a typing indicator, then the streamed Markdown answer with citation chips', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer(
      [
        delta('**Matice** je '),
        delta('obdélníkové pole čísel [1].'),
        citations([matrixCitation]),
        done,
      ],
      { holdBefore: 0 },
    )
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('status')).toHaveTextContent('Asistent píše odpověď…')
    expect(screen.getByText('Co je matice?')).toBeInTheDocument()
    expect(stream.questions).toEqual(['Co je matice?'])

    stream.release()

    await waitFor(() => expect(answer()).toHaveTextContent('Matice je obdélníkové pole čísel'))
    expect(within(answer()).getByText('Matice').tagName).toBe('STRONG')
    expect(await within(answer()).findByText('Lineární algebra.pdf, s. 3')).toBeInTheDocument()
    expect(answer()).not.toHaveTextContent('[1]')
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('opens the cited document at the cited page with the passage highlighted when a chip is clicked', async () => {
    stubAuth({ loggedInAs: null })
    stubPdf.reset()
    const scrolled: Element[] = []
    vi.spyOn(Element.prototype, 'scrollIntoView').mockImplementation(function (this: Element) {
      scrolled.push(this)
    })
    const twoLines = {
      ...matrixCitation,
      regions: [
        { page: 3, x: 72, y: 100, width: 200, height: 12 },
        { page: 3, x: 72, y: 114, width: 150, height: 12 },
      ],
    }
    stubDocument([readyDocument])
    stubAnswer([delta('Matice je pole čísel [1].'), citations([twoLines]), done])
    renderApp('/')
    await ask('Co je matice?')

    await userEvent.click(
      await within(answer()).findByRole('button', { name: 'Otevřít Lineární algebra.pdf, s. 3' }),
    )

    const viewer = await screen.findByRole('dialog', { name: 'Lineární algebra.pdf, s. 3' })
    const page = (n: number) => within(viewer).getByRole('region', { name: `Strana ${n}` })
    await within(viewer).findByRole('region', { name: 'Strana 3' })
    expect(stubPdf.opened).toEqual([`/api/documents/${matrixCitation.documentId}/file`])
    const highlights = within(page(3)).getAllByTestId('citation-highlight')
    expect(highlights).toHaveLength(2)
    expect(within(page(1)).queryAllByTestId('citation-highlight')).toHaveLength(0)
    await waitFor(() => expect(scrolled).toContain(highlights[0]))
    expect(
      within(viewer).getByRole('link', { name: 'Stáhnout Lineární algebra.pdf' }),
    ).toBeInTheDocument()

    await userEvent.click(within(viewer).getByRole('button', { name: 'Zavřít' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(answer()).toHaveTextContent('Matice je pole čísel')
  })

  it('names the section of a cited HTML document and opens it in a sandboxed frame', async () => {
    stubAuth({ loggedInAs: null })
    stubPdf.reset()
    stubDocument([htmlDocument])
    stubHtmlFile(graphsHtml)
    stubAnswer([delta('Strom nemá cykly [1].'), citations([treesCitation]), done])
    renderApp('/')
    await ask('Co je strom?')

    await userEvent.click(
      await within(answer()).findByRole('button', { name: 'Otevřít Grafy.html, oddíl Stromy' }),
    )

    const viewer = await screen.findByRole('dialog', { name: 'Grafy.html, oddíl Stromy' })
    const frame = await within(viewer).findByTitle('Grafy.html')
    await waitFor(() => expect(frame).toHaveAttribute('srcdoc', graphsHtml))
    expect(frame.getAttribute('sandbox')?.split(' ')).toEqual(['allow-same-origin'])
    expect(stubPdf.opened).toEqual([])
    expect(within(viewer).getByRole('link', { name: 'Stáhnout Grafy.html' })).toBeInTheDocument()
  })

  it('says the cited document was deleted instead of opening a broken viewer', async () => {
    stubAuth({ loggedInAs: null })
    stubPdf.reset()
    stubDocument([])
    stubAnswer([delta('Matice je pole čísel [1].'), citations([matrixCitation]), done])
    renderApp('/')
    await ask('Co je matice?')

    await userEvent.click(
      await within(answer()).findByRole('button', { name: 'Otevřít Lineární algebra.pdf, s. 3' }),
    )

    const viewer = await screen.findByRole('dialog', { name: 'Lineární algebra.pdf, s. 3' })
    expect(await within(viewer).findByRole('alert')).toHaveTextContent(
      'Tento dokument byl smazán, a proto ho už nelze zobrazit.',
    )
    expect(stubPdf.opened).toEqual([])
    expect(within(viewer).queryByRole('link', { name: /Stáhnout/ })).not.toBeInTheDocument()
    await userEvent.click(within(viewer).getByRole('button', { name: 'Zavřít' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('says the cited document has no file to show instead of opening it', async () => {
    stubAuth({ loggedInAs: null })
    stubPdf.reset()
    stubDocument([{ ...readyDocument, status: 'failed', failure: 'fileUnavailable' }])
    stubAnswer([delta('Matice je pole čísel [1].'), citations([matrixCitation]), done])
    renderApp('/')
    await ask('Co je matice?')

    await userEvent.click(
      await within(answer()).findByRole('button', { name: 'Otevřít Lineární algebra.pdf, s. 3' }),
    )

    const viewer = await screen.findByRole('dialog', { name: 'Lineární algebra.pdf, s. 3' })
    expect(await within(viewer).findByRole('alert')).toHaveTextContent(
      'Tento dokument se nepodařilo zpracovat, a proto ho nelze zobrazit.',
    )
    expect(stubPdf.opened).toEqual([])
    expect(within(viewer).queryByRole('link', { name: /Stáhnout/ })).not.toBeInTheDocument()
  })

  it('makes a chip clickable only once its citation has arrived', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([delta('Matice [1].'), citations([matrixCitation]), done], {
      holdBefore: 1,
    })
    renderApp('/')
    await ask('Co je matice?')

    expect(await within(answer()).findByText('[1]')).toBeInTheDocument()
    expect(within(answer()).queryByRole('button')).not.toBeInTheDocument()

    stream.release()
    expect(
      await within(answer()).findByRole('button', { name: 'Otevřít Lineární algebra.pdf, s. 3' }),
    ).toBeInTheDocument()
  })

  it('shows a chip for every number of a multi-citation marker', async () => {
    stubAuth({ loggedInAs: null })
    const graphs = {
      ...matrixCitation,
      number: 2,
      documentName: 'Grafy.pdf',
      page: null,
      heading: null,
    }
    stubAnswer([delta('Viz [1, 2].'), citations([matrixCitation, graphs]), done])
    renderApp('/')

    await ask('Co je graf?')

    expect(await within(answer()).findByText('Lineární algebra.pdf, s. 3')).toBeInTheDocument()
    expect(within(answer()).getByText('Grafy.pdf')).toBeInTheDocument()
  })

  it('leaves citation-like text inside code alone', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([delta('Index `a[1]` [1].'), citations([matrixCitation]), done])
    renderApp('/')

    await ask('Jak se indexuje?')

    expect(await within(answer()).findByText('a[1]')).toBeInTheDocument()
    expect(within(answer()).getByText('Lineární algebra.pdf, s. 3')).toBeInTheDocument()
  })

  it('does not render raw HTML from the answer', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([delta('Text <img src=x onerror="alert(1)"> <b>tučně</b>'), citations([]), done])
    renderApp('/')

    await ask('Otázka?')

    await waitFor(() => expect(answer()).toHaveTextContent('Text'))
    expect(answer().querySelector('img')).toBeNull()
    expect(answer().querySelector('b')).toBeNull()
  })

  it('shows the answer that the documents do not contain it, as the model wrote it', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([delta('Nahrané dokumenty odpověď neobsahují.'), citations([]), done])
    renderApp('/')

    await ask('Kdo vyhrál mistrovství světa?')

    await waitFor(() => expect(answer()).toHaveTextContent('Nahrané dokumenty odpověď neobsahují.'))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows a clear Czech error when the AI provider fails, keeping what already arrived', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([delta('Začátek odpovědi'), providerError])
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Asistent teď nemůže odpovědět, protože selhal poskytovatel AI. Zkuste to prosím za chvíli znovu.',
    )
    expect(answer()).toHaveTextContent('Začátek odpovědi')
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('shows a general Czech error when the answer cannot be loaded', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswerFailure(500)
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Odpověď se nepodařilo načíst. Zkuste to prosím znovu.',
    )
  })

  it('says when the question is too long', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswerFailure(400, { title: 'Too long', status: 400, code: 'questionTooLong' })
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Otázka je příliš dlouhá. Zkraťte ji prosím na nejvýše 2000 znaků.',
    )
  })

  it('says when the visitor can ask again after reaching the question limit', async () => {
    // Only Date is faked, so user events still run on real timers.
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date(2026, 10, 29, 14, 5))
    stubAuth({ loggedInAs: null })
    stubAnswerFailure(429, {
      title: 'Too many questions',
      status: 429,
      code: 'rateLimited',
      retryAt: new Date(2026, 10, 29, 14, 34, 20).toISOString(),
    })
    renderApp('/')

    await ask('Co je matice?')

    // Rounded up to the minute, so asking at the time shown works.
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dosáhli jste limitu otázek. Další otázku můžete položit v 14:35.',
    )
  })

  it('gives the date too when the visitor can ask again only on another day', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date(2026, 10, 29, 23, 50))
    stubAuth({ loggedInAs: null })
    stubAnswerFailure(429, {
      title: 'Too many questions',
      status: 429,
      code: 'rateLimited',
      retryAt: new Date(2026, 10, 30, 0, 40).toISOString(),
    })
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dosáhli jste limitu otázek. Další otázku můžete položit 30. 11. v 0:40.',
    )
  })

  it('still says the limit was reached when the time to ask again is missing', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswerFailure(429, { title: 'Too many questions', status: 429, code: 'rateLimited' })
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dosáhli jste limitu otázek. Zkuste to prosím později.',
    )
  })

  it('says when the daily AI cost cap is reached that the chatbot is available again tomorrow', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswerFailure(429, { title: 'Daily cap reached', status: 429, code: 'dailyCapReached' })
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dnešní limit nákladů na AI je vyčerpaný. Asistent bude znovu k dispozici zítra (po půlnoci).',
    )
  })

  it('prepares a CAPTCHA solution as soon as the page opens and sends it with the question', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/')

    await waitFor(() => expect(stream.challenges.count).toBe(1))
    await ask('Co je matice?')

    expect(await screen.findByText('Odpověď.')).toBeInTheDocument()
    expect(decodeSolution(stream.captchas[0])).toMatchObject({
      challenge: 'challenge-1',
      number: 42,
      signature: 'signature-1',
    })
    // The next question gets a fresh solution, prepared right away.
    await waitFor(() => expect(stream.challenges.count).toBe(2))
  })

  it('asks again with a new solution when the server refuses one, without the visitor noticing', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done], { refuseCaptchas: 1 })
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByText('Odpověď.')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(stream.captchas.map((c) => decodeSolution(c)?.challenge)).toEqual([
      'challenge-1',
      'challenge-2',
    ])
  })

  it('asks the visitor to reload the page when the new solution is refused too', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([done], { refuseCaptchas: 2 })
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Nepodařilo se ověřit, že otázku posílá člověk. Načtěte prosím stránku znovu.',
    )
  })

  it('sends no CAPTCHA solution for the logged-in admin', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/')

    await ask('Co je matice?')

    expect(await screen.findByText('Odpověď.')).toBeInTheDocument()
    expect(stream.captchas).toEqual([null])
    expect(stream.challenges.count).toBe(0)
  })

  it('does not send an empty question', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([done])
    renderApp('/')

    await ask('   ')

    expect(screen.getByRole('button', { name: 'Zeptat se' })).toBeDisabled()
    expect(stream.questions).toEqual([])
  })

  it('is linked from the navigation', async () => {
    stubAuth({ loggedInAs: null })
    renderApp('/')

    expect(screen.getByRole('link', { name: 'Chat' })).toHaveAttribute('href', '/')
    expect(
      screen.getByRole('heading', { level: 1, name: 'Zeptejte se na státnice' }),
    ).toBeInTheDocument()
  })

  it('redirects the old /chat address to the home page', async () => {
    stubAuth({ loggedInAs: null })
    const { router } = renderApp('/chat')

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Zeptejte se na státnice' }),
    ).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/')
  })
})
