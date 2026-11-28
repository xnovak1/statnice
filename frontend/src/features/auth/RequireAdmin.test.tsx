import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import { renderApp } from '../../test/renderApp'

describe('admin routes', () => {
  it('redirect a logged-out visitor to the log-in page', async () => {
    stubAuth({ loggedInAs: null })

    const { router } = renderApp('/admin')

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Přihlášení správce' }),
    ).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/login')
  })

  it('show the admin page to the logged-in admin', async () => {
    stubAuth({ loggedInAs: 'admin' })

    const { router } = renderApp('/admin')

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Správa dokumentů' }),
    ).toBeInTheDocument()
    await waitFor(() => expect(router.state.location.pathname).toBe('/admin'))
  })
})
