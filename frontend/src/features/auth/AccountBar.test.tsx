import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import { renderApp } from '../../test/renderApp'

describe('AccountBar', () => {
  it('shows the logged-in admin a log-out control that logs them out', async () => {
    const requests = stubAuth({ loggedInAs: 'admin' })
    const { router } = renderApp('/sprava')
    const user = userEvent.setup()

    expect(await screen.findByText('Účet: admin')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Odhlásit se' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/'))
    expect(requests.logOut).toBe(1)
    await waitFor(() =>
      expect(screen.queryByRole('button', { name: 'Odhlásit se' })).not.toBeInTheDocument(),
    )
  })

  it('shows no log-out control to visitors', async () => {
    stubAuth({ loggedInAs: null })
    renderApp('/')

    expect(await screen.findByText('Připravena (pgvector 0.8.7)')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Odhlásit se' })).not.toBeInTheDocument()
  })
})
