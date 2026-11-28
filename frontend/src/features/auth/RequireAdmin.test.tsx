import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import { renderApp } from '../../test/renderApp'

describe('admin routes', () => {
  it('redirect a logged-out visitor to the log-in page', async () => {
    stubAuth({ loggedInAs: null })

    const { router } = renderApp('/sprava')

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Přihlášení správce' }),
    ).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/prihlaseni')
  })

  it('show the admin page to the logged-in admin', async () => {
    stubAuth({ loggedInAs: 'admin' })

    const { router } = renderApp('/sprava')

    expect(await screen.findByRole('heading', { level: 1, name: 'Správa' })).toBeInTheDocument()
    await waitFor(() => expect(router.state.location.pathname).toBe('/sprava'))
  })
})
