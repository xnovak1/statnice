import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import {
  citations,
  delta,
  done,
  matrixCitation,
  providerError,
  stubAnswer,
  stubAnswerFailure,
} from '../../test/chatHandlers'
import { renderApp } from '../../test/renderApp'
import { algebra, graphs, stubTopics } from '../../test/topicHandlers'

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

  it('searches all topics by default', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/chat')

    expect(topicSelect()).toHaveTextContent('Všechna témata')
    await ask('Co je matice?')

    await waitFor(() => expect(stream.questions).toEqual(['Co je matice?']))
    expect(stream.topicIds).toEqual([null])
  })

  it('limits the question to the chosen topic', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([delta('Odpověď.'), citations([]), done])
    renderApp('/chat')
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
    renderApp('/chat')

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
    renderApp('/chat')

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

  it('shows a chip for every number of a multi-citation marker', async () => {
    stubAuth({ loggedInAs: null })
    const graphs = { ...matrixCitation, number: 2, documentName: 'Grafy.pdf', page: null }
    stubAnswer([delta('Viz [1, 2].'), citations([matrixCitation, graphs]), done])
    renderApp('/chat')

    await ask('Co je graf?')

    expect(await within(answer()).findByText('Lineární algebra.pdf, s. 3')).toBeInTheDocument()
    expect(within(answer()).getByText('Grafy.pdf')).toBeInTheDocument()
  })

  it('leaves citation-like text inside code alone', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([delta('Index `a[1]` [1].'), citations([matrixCitation]), done])
    renderApp('/chat')

    await ask('Jak se indexuje?')

    expect(await within(answer()).findByText('a[1]')).toBeInTheDocument()
    expect(within(answer()).getByText('Lineární algebra.pdf, s. 3')).toBeInTheDocument()
  })

  it('does not render raw HTML from the answer', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([delta('Text <img src=x onerror="alert(1)"> <b>tučně</b>'), citations([]), done])
    renderApp('/chat')

    await ask('Otázka?')

    await waitFor(() => expect(answer()).toHaveTextContent('Text'))
    expect(answer().querySelector('img')).toBeNull()
    expect(answer().querySelector('b')).toBeNull()
  })

  it('shows the answer that the documents do not contain it, as the model wrote it', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([delta('Nahrané dokumenty odpověď neobsahují.'), citations([]), done])
    renderApp('/chat')

    await ask('Kdo vyhrál mistrovství světa?')

    await waitFor(() => expect(answer()).toHaveTextContent('Nahrané dokumenty odpověď neobsahují.'))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows a clear Czech error when the AI provider fails, keeping what already arrived', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswer([delta('Začátek odpovědi'), providerError])
    renderApp('/chat')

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
    renderApp('/chat')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Odpověď se nepodařilo načíst. Zkuste to prosím znovu.',
    )
  })

  it('says when the question is too long', async () => {
    stubAuth({ loggedInAs: null })
    stubAnswerFailure(400, { title: 'Too long', status: 400, code: 'questionTooLong' })
    renderApp('/chat')

    await ask('Co je matice?')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Otázka je příliš dlouhá. Zkraťte ji prosím na nejvýše 2000 znaků.',
    )
  })

  it('does not send an empty question', async () => {
    stubAuth({ loggedInAs: null })
    const stream = stubAnswer([done])
    renderApp('/chat')

    await ask('   ')

    expect(screen.getByRole('button', { name: 'Zeptat se' })).toBeDisabled()
    expect(stream.questions).toEqual([])
  })

  it('is linked from the navigation', async () => {
    stubAuth({ loggedInAs: null })
    renderApp('/chat')

    expect(screen.getByRole('link', { name: 'Chat' })).toHaveAttribute('href', '/chat')
    expect(
      screen.getByRole('heading', { level: 1, name: 'Zeptejte se na státnice' }),
    ).toBeInTheDocument()
  })
})
