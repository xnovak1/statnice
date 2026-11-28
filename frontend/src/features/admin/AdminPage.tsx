import { strings } from '../../strings'

/** Placeholder admin page; the document and topic tickets fill it in. */
export function AdminPage() {
  return (
    <main className="mx-auto flex max-w-2xl flex-col gap-4 px-4 py-16">
      <h1 className="text-3xl font-bold tracking-tight text-slate-900">{strings.admin.heading}</h1>
      <p className="text-slate-600">{strings.admin.placeholder}</p>
    </main>
  )
}
