import { screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { SystemStatus } from '../../api/client'
import { server } from '../../test/server'
import { renderWithProviders } from '../../test/render'
import { HomePage } from './HomePage'

function respondWithStatus(status: SystemStatus) {
  server.use(http.get('/api/status', () => HttpResponse.json(status)))
}

describe('HomePage', () => {
  it('introduces the app in Czech', async () => {
    respondWithStatus({
      applicationName: 'Statnice',
      commit: 'unknown',
      database: { state: 'ready', pgvectorVersion: '0.8.7' },
    })

    renderWithProviders(<HomePage />)

    expect(screen.getByRole('heading', { level: 1, name: 'Statnice' })).toBeInTheDocument()
    expect(screen.getByText('Studijní asistent ke státnicím')).toBeInTheDocument()
  })

  it('shows that the database is ready, with the pgvector version from the API', async () => {
    respondWithStatus({
      applicationName: 'Statnice',
      commit: 'unknown',
      database: { state: 'ready', pgvectorVersion: '0.8.7' },
    })

    renderWithProviders(<HomePage />)

    expect(await screen.findByText('Připravena (pgvector 0.8.7)')).toBeInTheDocument()
  })

  it('shows that the database is unavailable', async () => {
    respondWithStatus({
      applicationName: 'Statnice',
      commit: 'unknown',
      database: { state: 'unavailable', pgvectorVersion: null },
    })

    renderWithProviders(<HomePage />)

    expect(await screen.findByText('Nedostupná')).toBeInTheDocument()
  })

  it('tells the user when the status cannot be loaded', async () => {
    server.use(http.get('/api/status', () => new HttpResponse(null, { status: 500 })))

    renderWithProviders(<HomePage />)

    expect(await screen.findByRole('alert')).toHaveTextContent('Stav systému se nepodařilo načíst.')
  })
})
