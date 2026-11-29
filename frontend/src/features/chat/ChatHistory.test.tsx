import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { cleanup } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import {
  citations,
  delta,
  done,
  matrixCitation,
  providerError,
  stubAnswer,
} from '../../test/chatHandlers'
import { stubPdf } from '../../test/reactPdfStub'
import { renderApp } from '../../test/renderApp'
import { algebra, graphs, stubTopics } from '../../test/topicHandlers'

vi.mock('react-pdf', () => import('../../test/reactPdfStub'))

async function ask(question: string) {
  const user = userEvent.setup()
  await user.type(screen.getByLabelText('Vaše otázka'), question)
  await user.click(screen.getByRole('button', { name: 'Zeptat se' }))
}

const answers = () => screen.queryAllByRole('article', { name: 'Odpověď' })
const history = () => screen.getByRole('navigation', { name: 'Historie konverzací' })
const reload = () => {
  cleanup()
  renderApp('/chat')
}

/** Asks and waits until the answer, which contains `answerText`, is complete. */
async function askAndWait(question: string, answerText: string) {
  const before = answers().length
  await ask(question)
  await waitFor(() => {
    expect(answers()).toHaveLength(before + 1)
    expect(answers()[before]).toHaveTextContent(answerText)
    expect(answers()[before]).toHaveAttribute('aria-busy', 'false')
  })
}

describe('Follow-up questions and chat history (F1, F8)', () => {
  beforeEach(() => {
    stubTopics([algebra, graphs])
    stubAuth({ loggedInAs: null })
  })

  it('sends the earlier turns with a follow-up and shows the whole conversation', async () => {
    const stream = stubAnswer([
      delta('Matice je pole čísel [1].'),
      citations([matrixCitation]),
      done,
    ])
    renderApp('/chat')

    await askAndWait('Co je matice?', 'Matice je pole čísel')
    await ask('A jak se liší od determinantu?')

    await waitFor(() => expect(stream.questions).toHaveLength(2))
    expect(stream.histories).toEqual([
      [],
      [{ question: 'Co je matice?', answer: 'Matice je pole čísel [1].' }],
    ])
    await waitFor(() => expect(answers()).toHaveLength(2))
    expect(screen.getByText('Co je matice?', { selector: 'main section *' })).toBeInTheDocument()
    expect(
      screen.getByText('A jak se liší od determinantu?', { selector: 'main section *' }),
    ).toBeInTheDocument()
  })

  it('does not send a failed turn as context', async () => {
    stubAnswer([delta('Začátek'), providerError])
    renderApp('/chat')
    await ask('Co je matice?')
    expect(await screen.findByRole('alert')).toBeInTheDocument()

    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    await ask('Co je determinant?')

    await waitFor(() => expect(stream.histories).toEqual([[]]))
  })

  it('starts a new conversation with no earlier turns', async () => {
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/chat')
    await askAndWait('Co je matice?', 'Odpověď.')

    await userEvent.click(screen.getByRole('button', { name: 'Nová konverzace' }))

    expect(answers()).toHaveLength(0)
    expect(screen.queryByText('Co je matice?', { selector: 'main section *' })).toBeNull()
    await ask('Co je graf?')
    await waitFor(() => expect(stream.histories).toEqual([[], []]))
  })

  it('restores the conversation with working citations after a reload', async () => {
    stubPdf.reset()
    stubAnswer([delta('Matice je pole čísel [1].'), citations([matrixCitation]), done])
    renderApp('/chat')
    await askAndWait('Co je matice?', 'Matice je pole čísel')

    reload()

    const [restored] = await waitFor(() => {
      expect(answers()).toHaveLength(1)
      return answers()
    })
    expect(restored).toHaveTextContent('Matice je pole čísel')
    await userEvent.click(
      within(restored).getByRole('button', { name: 'Otevřít Lineární algebra.pdf, s. 3' }),
    )
    expect(
      await screen.findByRole('dialog', { name: 'Lineární algebra.pdf, s. 3' }),
    ).toBeInTheDocument()
    await waitFor(() =>
      expect(stubPdf.opened).toEqual([`/api/documents/${matrixCitation.documentId}/file`]),
    )
  })

  it('lists past conversations in the sidebar, newest first, and reopens one to follow up on', async () => {
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/chat')
    await askAndWait('Co je matice?', 'Odpověď.')
    await userEvent.click(screen.getByRole('button', { name: 'Nová konverzace' }))
    await askAndWait('Co je graf?', 'Odpověď.')

    const items = within(history()).getAllByRole('button')
    expect(items.map((item) => item.textContent)).toEqual(['Co je graf?', 'Co je matice?'])
    expect(within(history()).getByRole('button', { name: 'Co je graf?' })).toHaveAttribute(
      'aria-current',
      'true',
    )

    await userEvent.click(within(history()).getByRole('button', { name: 'Co je matice?' }))

    expect(answers()).toHaveLength(1)
    expect(screen.getByText('Co je matice?', { selector: 'main section *' })).toBeInTheDocument()
    await ask('A co determinant?')
    await waitFor(() =>
      expect(stream.histories[2]).toEqual([{ question: 'Co je matice?', answer: 'Odpověď.' }]),
    )
  })

  it('restores the exam topic of a reopened conversation', async () => {
    stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/chat')
    const user = userEvent.setup()
    await user.click(screen.getByRole('combobox', { name: 'Téma' }))
    await user.click(await screen.findByRole('option', { name: 'Grafy' }))
    await askAndWait('Co je graf?', 'Odpověď.')
    await user.click(screen.getByRole('button', { name: 'Nová konverzace' }))
    expect(screen.getByRole('combobox', { name: 'Téma' })).toHaveTextContent('Všechna témata')

    await user.click(within(history()).getByRole('button', { name: 'Co je graf?' }))

    expect(screen.getByRole('combobox', { name: 'Téma' })).toHaveTextContent('Grafy')
  })

  it('clears all stored conversations', async () => {
    stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/chat')
    await askAndWait('Co je matice?', 'Odpověď.')
    await userEvent.click(screen.getByRole('button', { name: 'Nová konverzace' }))
    await askAndWait('Co je graf?', 'Odpověď.')

    await userEvent.click(screen.getByRole('button', { name: 'Vymazat historii' }))

    expect(within(history()).queryAllByRole('button')).toHaveLength(0)
    expect(within(history()).getByText('Zatím žádné konverzace.')).toBeInTheDocument()
    expect(answers()).toHaveLength(0)
    expect(screen.getByRole('button', { name: 'Vymazat historii' })).toBeDisabled()
    reload()
    expect(within(history()).queryAllByRole('button')).toHaveLength(0)
    expect(answers()).toHaveLength(0)
  })

  it('starts empty when the stored history is unreadable', () => {
    localStorage.setItem('statnice.conversations', '{not json')
    renderApp('/chat')

    expect(within(history()).getByText('Zatím žádné konverzace.')).toBeInTheDocument()
    expect(screen.getByLabelText('Vaše otázka')).toBeInTheDocument()
  })
})
