import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'
import { algebra, graphs, stubTopics } from '../../test/topicHandlers'

function topicItem(name: string) {
  return within(screen.getByText(name, { selector: 'span' }).closest('li')!)
}

describe('AdminTopicsPage', () => {
  it('lists the exam topics', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubTopics([graphs, algebra])

    renderApp('/admin/topics')

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Témata státnic' }),
    ).toBeInTheDocument()
    const items = await screen.findAllByRole('listitem')
    expect(items.map((item) => item.querySelector('span')?.textContent)).toEqual([
      'Algebra',
      'Grafy',
    ])
  })

  it('says when there are no topics yet', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubTopics([])

    renderApp('/admin/topics')

    expect(await screen.findByText('Zatím nejsou vytvořená žádná témata.')).toBeInTheDocument()
  })

  it('creates a topic and shows it in the list', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const requests = stubTopics([graphs])
    const user = userEvent.setup()
    renderApp('/admin/topics')

    await user.type(await screen.findByLabelText('Název nového tématu'), 'Algebra')
    await user.click(screen.getByRole('button', { name: 'Přidat' }))

    expect(await screen.findByText('Algebra', { selector: 'span' })).toBeInTheDocument()
    expect(requests.created).toEqual(['Algebra'])
    expect(screen.getByLabelText('Název nového tématu')).toHaveValue('')
  })

  it.each([
    ['Grafy', 'Téma s tímto názvem už existuje. Zvolte jiný název.'],
    ['   ', 'Napište název tématu.'],
  ])('explains in Czech why the name %j is rejected', async (name, message) => {
    stubAuth({ loggedInAs: 'admin' })
    stubTopics([graphs])
    const user = userEvent.setup()
    renderApp('/admin/topics')

    await user.type(await screen.findByLabelText('Název nového tématu'), name)
    await user.click(screen.getByRole('button', { name: 'Přidat' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
  })

  it('clears the error once the admin edits the name', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubTopics([graphs])
    const user = userEvent.setup()
    renderApp('/admin/topics')

    await user.type(await screen.findByLabelText('Název nového tématu'), 'Grafy')
    await user.click(screen.getByRole('button', { name: 'Přidat' }))
    await screen.findByRole('alert')
    await user.type(screen.getByLabelText('Název nového tématu'), ' 2')

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('explains a name that is too long', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubTopics([])
    server.use(
      http.post('/api/admin/topics', () =>
        HttpResponse.json(
          { status: 400, code: 'nameTooLong', maxNameLength: 200 },
          { status: 400, headers: { 'Content-Type': 'application/problem+json' } },
        ),
      ),
    )
    const user = userEvent.setup()
    renderApp('/admin/topics')

    await user.type(await screen.findByLabelText('Název nového tématu'), 'Velmi dlouhé téma')
    await user.click(screen.getByRole('button', { name: 'Přidat' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Název je příliš dlouhý. Může mít nejvýše 200 znaků.',
    )
  })

  it('renames a topic', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const requests = stubTopics([graphs])
    const user = userEvent.setup()
    renderApp('/admin/topics')

    await user.click(await screen.findByRole('button', { name: 'Přejmenovat Grafy' }))
    const input = screen.getByLabelText('Nový název tématu Grafy')
    expect(input).toHaveValue('Grafy')
    await user.clear(input)
    await user.type(input, 'Teorie grafů')
    await user.click(screen.getByRole('button', { name: 'Uložit' }))

    expect(await screen.findByText('Teorie grafů', { selector: 'span' })).toBeInTheDocument()
    expect(requests.renamed).toEqual([{ id: graphs.id, name: 'Teorie grafů' }])
  })

  it('explains a rename to a name another topic has', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubTopics([graphs, algebra])
    const user = userEvent.setup()
    renderApp('/admin/topics')

    await user.click(await screen.findByRole('button', { name: 'Přejmenovat Grafy' }))
    const input = screen.getByLabelText('Nový název tématu Grafy')
    await user.clear(input)
    await user.type(input, 'algebra')
    await user.click(screen.getByRole('button', { name: 'Uložit' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Téma s tímto názvem už existuje. Zvolte jiný název.',
    )
    expect(screen.getByLabelText('Nový název tématu Grafy')).toHaveValue('algebra')
  })

  it('cancels a rename', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const requests = stubTopics([graphs])
    const user = userEvent.setup()
    renderApp('/admin/topics')

    await user.click(await screen.findByRole('button', { name: 'Přejmenovat Grafy' }))
    await user.click(screen.getByRole('button', { name: 'Zrušit' }))

    expect(screen.queryByLabelText('Nový název tématu Grafy')).not.toBeInTheDocument()
    expect(requests.renamed).toEqual([])
  })

  it('deletes a topic after the admin confirms that its documents stay', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const requests = stubTopics([graphs, algebra])
    const user = userEvent.setup()
    renderApp('/admin/topics')

    await user.click(await screen.findByRole('button', { name: 'Smazat Grafy' }))
    expect(topicItem('Grafy').getByText(/Dokumenty zůstanou/)).toBeInTheDocument()
    expect(requests.deleted).toEqual([])
    await user.click(topicItem('Grafy').getByRole('button', { name: 'Ano, smazat' }))

    await waitFor(() =>
      expect(screen.queryByText('Grafy', { selector: 'span' })).not.toBeInTheDocument(),
    )
    expect(requests.deleted).toEqual([graphs.id])
    expect(screen.getByText('Algebra', { selector: 'span' })).toBeInTheDocument()
  })

  it('is linked from the navigation only for the admin', async () => {
    stubAuth({ loggedInAs: 'admin' })
    stubTopics([])

    renderApp('/documents')

    await waitFor(() =>
      expect(screen.getByRole('link', { name: 'Témata' })).toHaveAttribute('href', '/admin/topics'),
    )
  })

  it('is not linked for visitors', async () => {
    stubAuth({ loggedInAs: null })
    stubTopics([])

    renderApp('/')

    await screen.findByRole('link', { name: 'Dokumenty' })
    expect(screen.queryByRole('link', { name: 'Témata' })).not.toBeInTheDocument()
  })
})
