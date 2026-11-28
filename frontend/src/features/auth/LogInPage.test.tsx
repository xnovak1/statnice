import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { stubAuth } from '../../test/authHandlers'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'

async function logIn(userName: string, password: string) {
  const user = userEvent.setup()
  await user.type(await screen.findByLabelText('Uživatelské jméno'), userName)
  await user.type(screen.getByLabelText('Heslo'), password)
  await user.click(screen.getByRole('button', { name: 'Přihlásit se' }))
}

describe('LogInPage', () => {
  it('logs the admin in and takes them back to the admin page they asked for', async () => {
    const requests = stubAuth({ loggedInAs: null })
    const { router } = renderApp('/admin')

    await logIn('admin', 'correct horse battery staple')

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Správa dokumentů' }),
    ).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/admin')
    expect(requests.logIn).toEqual([
      { userName: 'admin', password: 'correct horse battery staple' },
    ])
  })

  it('shows one error that does not say whether the name or the password was wrong', async () => {
    stubAuth({ loggedInAs: null })
    const { router } = renderApp('/login')

    await logIn('admin', 'wrong password')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Nesprávné uživatelské jméno nebo heslo.',
    )
    expect(router.state.location.pathname).toBe('/login')
    expect(screen.getByLabelText('Heslo')).toHaveValue('')
  })

  it('tells the user when the log-in fails for another reason', async () => {
    stubAuth({ loggedInAs: null })
    server.use(http.post('/api/auth/login', () => new HttpResponse(null, { status: 500 })))
    renderApp('/login')

    await logIn('admin', 'correct horse battery staple')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Přihlášení se nezdařilo. Zkuste to prosím znovu.',
    )
  })

  it('sends an already logged-in admin on to the admin page', async () => {
    stubAuth({ loggedInAs: 'admin' })
    const { router } = renderApp('/login')

    await waitFor(() => expect(router.state.location.pathname).toBe('/admin'))
  })
})
