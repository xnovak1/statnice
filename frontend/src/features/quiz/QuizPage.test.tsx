import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import { decodeSolution } from '../../test/captchaHandlers'
import { matrixCitation } from '../../test/chatHandlers'
import { readyDocument, stubDocument } from '../../test/documentHandlers'
import {
  graphQuestion,
  held,
  matrixQuestion,
  stubQuizEvaluations,
  stubQuizQuestions,
} from '../../test/quizHandlers'
import { stubPdf } from '../../test/reactPdfStub'
import { renderApp } from '../../test/renderApp'
import { algebra, graphs, stubTopics } from '../../test/topicHandlers'

vi.mock('react-pdf', () => import('../../test/reactPdfStub'))

const answerBox = () => screen.getByLabelText('Vaše odpověď')
const submitButton = () => screen.getByRole('button', { name: 'Odeslat odpověď' })
const evaluation = () => screen.getByRole('article', { name: 'Hodnocení' })
const topicSelect = () => screen.getByRole('combobox', { name: 'Téma' })

async function start() {
  await userEvent.click(screen.getByRole('button', { name: 'Začít kvíz' }))
}

async function answer(text: string) {
  await userEvent.type(answerBox(), text)
  await userEvent.click(submitButton())
}

const partial = {
  verdict: 'partial' as const,
  feedback: 'Chybí, že jde o **pole čísel** [1].',
  citations: [matrixCitation],
}

describe('QuizPage', () => {
  beforeEach(() => {
    stubTopics([algebra, graphs])
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('is linked from the navigation as Kvíz', async () => {
    stubAuth({ loggedInAs: null })
    renderApp('/')

    await userEvent.click(screen.getByRole('link', { name: 'Kvíz' }))

    expect(screen.getByRole('heading', { level: 1, name: 'Kvíz' })).toBeInTheDocument()
  })

  it('generates a question, evaluates the answer and shows the verdict with cited feedback', async () => {
    stubAuth({ loggedInAs: null })
    const questionHold = held()
    const evaluationHold = held()
    stubQuizQuestions([matrixQuestion], { holdUntil: questionHold.until })
    const evaluations = stubQuizEvaluations([partial], { holdUntil: evaluationHold.until })
    renderApp('/quiz')

    await start()
    expect(await screen.findByRole('status')).toHaveTextContent('Připravuji otázku…')
    questionHold.release()

    expect(await screen.findByRole('heading', { name: 'Co je matice?' })).toBeInTheDocument()
    expect(submitButton()).toBeDisabled()
    await userEvent.type(answerBox(), '   ')
    expect(submitButton()).toBeDisabled()
    await userEvent.clear(answerBox())

    await answer('Matice je tabulka.')
    expect(await screen.findByRole('status')).toHaveTextContent('Hodnotím odpověď…')
    expect(evaluations.requests).toEqual([
      {
        question: 'Co je matice?',
        chunkIds: matrixQuestion.chunkIds,
        answer: 'Matice je tabulka.',
      },
    ])
    evaluationHold.release()

    expect(await screen.findByText('Částečně správně')).toBeInTheDocument()
    expect(evaluation()).toHaveTextContent('Chybí, že jde o pole čísel')
    expect(within(evaluation()).getByText('pole čísel').tagName).toBe('STRONG')
    expect(
      within(evaluation()).getByRole('button', { name: 'Otevřít Lineární algebra.pdf, s. 3' }),
    ).toBeInTheDocument()
    expect(screen.getByText('Matice je tabulka.')).toBeInTheDocument()
    expect(screen.getByText('Správně: 0 / 1')).toBeInTheDocument()
  })

  it('opens the cited passage in the viewer when a chip in the feedback is clicked', async () => {
    stubAuth({ loggedInAs: null })
    stubPdf.reset()
    vi.spyOn(Element.prototype, 'scrollIntoView').mockImplementation(() => {})
    stubDocument([readyDocument])
    stubQuizQuestions([matrixQuestion])
    stubQuizEvaluations([partial])
    renderApp('/quiz')
    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })
    await answer('Matice je tabulka.')

    await userEvent.click(
      await within(evaluation()).findByRole('button', {
        name: 'Otevřít Lineární algebra.pdf, s. 3',
      }),
    )

    const viewer = await screen.findByRole('dialog', { name: 'Lineární algebra.pdf, s. 3' })
    const page = await within(viewer).findByRole('region', { name: 'Strana 3' })
    expect(within(page).getAllByTestId('citation-highlight')).toHaveLength(1)
    expect(stubPdf.opened).toEqual([`/api/documents/${matrixCitation.documentId}/file`])
  })

  it('counts the correct answers and moves to the next question', async () => {
    stubAuth({ loggedInAs: null })
    const questions = stubQuizQuestions([matrixQuestion, graphQuestion])
    stubQuizEvaluations([
      { verdict: 'correct', feedback: 'Ano [1].', citations: [matrixCitation] },
      { verdict: 'incorrect', feedback: 'Ne.', citations: [] },
    ])
    renderApp('/quiz')
    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })

    await answer('Pole čísel.')
    expect(await screen.findByText('Správně')).toBeInTheDocument()
    expect(screen.getByText('Správně: 1 / 1')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Další otázka' }))
    expect(await screen.findByRole('heading', { name: 'Co je graf?' })).toBeInTheDocument()
    expect(answerBox()).toHaveValue('')
    await answer('Nevím.')

    expect(await screen.findByText('Špatně')).toBeInTheDocument()
    expect(screen.getByText('Správně: 1 / 2')).toBeInTheDocument()
    // The next question avoids the passages already used in this quiz.
    expect(questions.requests).toEqual([
      { excludeChunkIds: [] },
      { excludeChunkIds: matrixQuestion.chunkIds },
    ])
  })

  it('skips a question without counting it', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([matrixQuestion, graphQuestion])
    const evaluations = stubQuizEvaluations([partial])
    renderApp('/quiz')
    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })

    await userEvent.click(screen.getByRole('button', { name: 'Přeskočit' }))

    expect(await screen.findByRole('heading', { name: 'Co je graf?' })).toBeInTheDocument()
    expect(evaluations.requests).toEqual([])
    expect(screen.getByText('Správně: 0 / 0')).toBeInTheDocument()
  })

  it('says when the AI provider fails to generate a question and lets the visitor try again', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([{ status: 502, code: 'providerError' }, matrixQuestion])
    renderApp('/quiz')

    await start()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Asistent teď nemůže odpovědět, protože selhal poskytovatel AI. Zkuste to prosím za chvíli znovu.',
    )
    await userEvent.click(screen.getByRole('button', { name: 'Zkusit znovu' }))
    expect(await screen.findByRole('heading', { name: 'Co je matice?' })).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('keeps the answer when the evaluation fails, so it can be sent again', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([matrixQuestion])
    const evaluations = stubQuizEvaluations([{ status: 502, code: 'providerError' }, partial])
    renderApp('/quiz')
    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })

    await answer('Matice je tabulka.')

    expect(await screen.findByRole('alert')).toHaveTextContent('selhal poskytovatel AI')
    expect(answerBox()).toHaveValue('Matice je tabulka.')
    await userEvent.click(submitButton())
    expect(await screen.findByText('Částečně správně')).toBeInTheDocument()
    expect(evaluations.requests).toHaveLength(2)
  })

  it('says when the visitor can continue after reaching the question limit', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date(2026, 10, 29, 14, 5))
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([
      {
        status: 429,
        code: 'rateLimited',
        retryAt: new Date(2026, 10, 29, 14, 34, 20).toISOString(),
      },
    ])
    renderApp('/quiz')

    await start()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dosáhli jste limitu otázek. Další otázku můžete položit v 14:35.',
    )
  })

  it('says when the daily AI cost cap is reached that the quiz is available again tomorrow', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([matrixQuestion])
    stubQuizEvaluations([{ status: 429, code: 'dailyCapReached' }])
    renderApp('/quiz')
    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })

    await answer('Matice je tabulka.')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dnešní limit nákladů na AI je vyčerpaný. Asistent bude znovu k dispozici zítra (po půlnoci).',
    )
  })

  it('says when the answer is too long', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([matrixQuestion])
    stubQuizEvaluations([{ status: 400, code: 'answerTooLong' }])
    renderApp('/quiz')
    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })

    await answer('Matice je tabulka.')

    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent(
        'Odpověď je příliš dlouhá. Zkraťte ji prosím na nejvýše 2000 znaků.',
      ),
    )
  })

  it('asks about all topics by default and limits the quiz to the chosen topic', async () => {
    stubAuth({ loggedInAs: null })
    const questions = stubQuizQuestions([matrixQuestion, graphQuestion])
    renderApp('/quiz')
    const user = userEvent.setup()
    expect(topicSelect()).toHaveTextContent('Všechna témata')

    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })
    await user.click(topicSelect())
    await user.click(await screen.findByRole('option', { name: 'Grafy' }))
    expect(topicSelect()).toHaveTextContent('Grafy')
    await user.click(screen.getByRole('button', { name: 'Přeskočit' }))

    expect(await screen.findByRole('heading', { name: 'Co je graf?' })).toBeInTheDocument()
    expect(questions.requests).toEqual([
      { excludeChunkIds: [] },
      { topicId: graphs.id, excludeChunkIds: matrixQuestion.chunkIds },
    ])
  })

  it('explains when there are no ready documents to ask about', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([{ status: 409, code: 'noPassages' }])
    renderApp('/quiz')

    await start()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Zatím nejsou připravené žádné dokumenty, ze kterých by šlo položit otázku.',
    )
  })

  it('explains when the chosen topic has no ready documents to ask about', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([{ status: 409, code: 'noPassages' }])
    renderApp('/quiz')
    const user = userEvent.setup()
    await user.click(topicSelect())
    await user.click(await screen.findByRole('option', { name: 'Algebra' }))

    await start()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'K tomuto tématu zatím nejsou připravené žádné dokumenty, ze kterých by šlo položit otázku. Vyberte prosím jiné téma.',
    )
  })

  it('says when the chosen topic no longer exists', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([{ status: 400, code: 'unknownTopic' }])
    renderApp('/quiz')

    await start()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Zvolené téma už neexistuje. Vyberte prosím jiné.',
    )
  })

  it("offers a new question when the question's document was deleted before the evaluation", async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([matrixQuestion, graphQuestion])
    stubQuizEvaluations([{ status: 409, code: 'quizSourcesGone' }])
    renderApp('/quiz')
    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })

    await answer('Matice je tabulka.')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Dokument, ze kterého otázka vznikla, mezitím někdo smazal. Vyžádejte si prosím novou otázku.',
    )
    await userEvent.click(screen.getByRole('button', { name: 'Nová otázka' }))
    expect(await screen.findByRole('heading', { name: 'Co je graf?' })).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('prepares CAPTCHA solutions as soon as the page opens and sends a fresh one with each request', async () => {
    stubAuth({ loggedInAs: null })
    const questions = stubQuizQuestions([matrixQuestion])
    const evaluations = stubQuizEvaluations([partial])
    renderApp('/quiz')

    await waitFor(() => expect(questions.challenges.count).toBe(1))
    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })
    await answer('Matice je tabulka.')

    expect(await screen.findByText('Částečně správně')).toBeInTheDocument()
    expect(decodeSolution(questions.captchas[0])).toMatchObject({
      challenge: 'challenge-1',
      number: 42,
      signature: 'signature-1',
    })
    expect(decodeSolution(evaluations.captchas[0])?.challenge).toBe('challenge-2')
    // The next request gets a fresh solution, prepared right away.
    await waitFor(() => expect(questions.challenges.count).toBe(3))
  })

  it('sends the request again with a new solution when the server refuses one, without the visitor noticing', async () => {
    stubAuth({ loggedInAs: null })
    const questions = stubQuizQuestions([matrixQuestion], { refuseCaptchas: 1 })
    const evaluations = stubQuizEvaluations([partial], { refuseCaptchas: 1 })
    renderApp('/quiz')

    await start()
    expect(await screen.findByRole('heading', { name: 'Co je matice?' })).toBeInTheDocument()
    await answer('Matice je tabulka.')

    expect(await screen.findByText('Částečně správně')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(questions.captchas.map((c) => decodeSolution(c)?.challenge)).toEqual([
      'challenge-1',
      'challenge-2',
    ])
    expect(evaluations.captchas.map((c) => decodeSolution(c)?.challenge)).toEqual([
      'challenge-3',
      'challenge-4',
    ])
  })

  it('asks the visitor to reload the page when the new solution is refused too', async () => {
    stubAuth({ loggedInAs: null })
    stubQuizQuestions([matrixQuestion], { refuseCaptchas: 2 })
    renderApp('/quiz')

    await start()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Nepodařilo se ověřit, že kvíz používá člověk. Načtěte prosím stránku znovu.',
    )
  })

  it('sends no CAPTCHA solution for the logged-in admin', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const questions = stubQuizQuestions([matrixQuestion])
    const evaluations = stubQuizEvaluations([partial])
    renderApp('/quiz')

    await start()
    await screen.findByRole('heading', { name: 'Co je matice?' })
    await answer('Matice je tabulka.')

    expect(await screen.findByText('Částečně správně')).toBeInTheDocument()
    expect(questions.captchas).toEqual([null])
    expect(evaluations.captchas).toEqual([null])
    expect(questions.challenges.count).toBe(0)
  })
})
