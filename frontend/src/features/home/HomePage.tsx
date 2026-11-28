import type { SystemStatus } from '../../api/client'
import { strings } from '../../strings'
import { useSystemStatus } from './useSystemStatus'

export function HomePage() {
  return (
    <main className="mx-auto flex min-h-screen max-w-2xl flex-col gap-8 px-4 py-16">
      <header>
        <h1 className="text-4xl font-bold tracking-tight text-slate-900">{strings.appName}</h1>
        <p className="mt-2 text-lg text-slate-600">{strings.tagline}</p>
      </header>
      <SystemStatusCard />
    </main>
  )
}

function SystemStatusCard() {
  const status = useSystemStatus()

  return (
    <section
      aria-labelledby="system-status-heading"
      className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <h2 id="system-status-heading" className="text-lg font-semibold text-slate-900">
        {strings.status.heading}
      </h2>
      {status.isPending && <p className="mt-3 text-slate-500">{strings.status.loading}</p>}
      {status.isError && (
        <p role="alert" className="mt-3 text-red-700">
          {strings.status.loadFailed}
        </p>
      )}
      {status.isSuccess && (
        <dl className="mt-3 grid grid-cols-[auto_1fr] gap-x-4">
          <dt className="text-slate-500">{strings.status.database}</dt>
          <dd className="font-medium text-slate-900">{describeDatabase(status.data.database)}</dd>
        </dl>
      )}
    </section>
  )
}

function describeDatabase(database: SystemStatus['database']): string {
  switch (database.state) {
    case 'ready':
      return strings.status.ready(database.pgvectorVersion ?? '?')
    case 'missingPgvector':
      return strings.status.missingPgvector
    case 'unavailable':
      return strings.status.unavailable
  }
}
