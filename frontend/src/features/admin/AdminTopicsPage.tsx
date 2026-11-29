import { type FormEvent, useState } from 'react'
import type { Topic } from '../../api/client'
import { strings } from '../../strings'
import {
  type TopicRejection,
  TopicRejectedError,
  useCreateTopic,
  useDeleteTopic,
  useRenameTopic,
  useTopics,
} from '../topics/useTopics'

const t = strings.topics

/** The admin's exam topics (F6): create, rename and delete them. */
export function AdminTopicsPage() {
  return (
    <main className="mx-auto flex max-w-3xl flex-col gap-8 px-4 py-12">
      <h1 className="text-3xl font-bold tracking-tight text-slate-900">{t.heading}</h1>
      <p className="text-slate-600">{t.intro}</p>
      <CreateTopicForm />
      <TopicList />
    </main>
  )
}

function CreateTopicForm() {
  const [name, setName] = useState('')
  const create = useCreateTopic()

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    create.mutate(name, { onSuccess: () => setName('') })
  }

  return (
    <section
      aria-labelledby="create-topic-heading"
      className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <h2 id="create-topic-heading" className="text-lg font-semibold text-slate-900">
        {t.create.heading}
      </h2>
      <form onSubmit={handleSubmit} className="mt-4 flex flex-wrap items-end gap-3">
        <label className="flex min-w-64 flex-1 flex-col gap-1 text-sm font-medium text-slate-700">
          {t.create.name}
          <input
            value={name}
            onChange={(event) => {
              setName(event.target.value)
              create.reset()
            }}
            className={inputClassName}
          />
        </label>
        <button type="submit" disabled={create.isPending} className={primaryButtonClassName}>
          {create.isPending ? t.create.submitting : t.create.submit}
        </button>
      </form>
      {create.isError && <ErrorMessage error={create.error} />}
    </section>
  )
}

function TopicList() {
  const topics = useTopics()

  if (topics.isPending) {
    return <p className="text-slate-500">{t.loading}</p>
  }
  if (topics.isError) {
    return (
      <p role="alert" className="rounded-md bg-red-50 p-3 text-red-800">
        {t.loadFailed}
      </p>
    )
  }
  if (topics.data.length === 0) {
    return <p className="text-slate-600">{t.empty}</p>
  }

  return (
    <ul
      aria-label={t.listLabel}
      className="divide-y divide-slate-100 rounded-xl border border-slate-200 bg-white shadow-sm"
    >
      {topics.data.map((topic) => (
        <TopicItem key={topic.id} topic={topic} />
      ))}
    </ul>
  )
}

function TopicItem({ topic }: { topic: Topic }) {
  const [mode, setMode] = useState<'view' | 'rename' | 'confirmDelete'>('view')
  const [name, setName] = useState(topic.name)
  const rename = useRenameTopic()
  const remove = useDeleteTopic()

  function handleRename(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    rename.mutate({ id: topic.id, name }, { onSuccess: () => setMode('view') })
  }

  if (mode === 'rename') {
    return (
      <li className="px-4 py-3">
        <form onSubmit={handleRename} className="flex flex-wrap items-center gap-2">
          <input
            aria-label={t.rename.newName(topic.name)}
            value={name}
            onChange={(event) => {
              setName(event.target.value)
              rename.reset()
            }}
            autoFocus
            className={`${inputClassName} min-w-64 flex-1`}
          />
          <button type="submit" disabled={rename.isPending} className={primaryButtonClassName}>
            {t.rename.save}
          </button>
          <button
            type="button"
            onClick={() => {
              setMode('view')
              setName(topic.name)
              rename.reset()
            }}
            className={secondaryButtonClassName}
          >
            {t.cancel}
          </button>
        </form>
        {rename.isError && <ErrorMessage error={rename.error} />}
      </li>
    )
  }

  return (
    <li className="px-4 py-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-medium text-slate-900">{topic.name}</span>
        {mode === 'view' && (
          <div className="flex gap-2">
            <button
              type="button"
              aria-label={t.rename.label(topic.name)}
              onClick={() => {
                setName(topic.name)
                setMode('rename')
              }}
              className={secondaryButtonClassName}
            >
              {t.rename.button}
            </button>
            <button
              type="button"
              aria-label={t.delete.label(topic.name)}
              onClick={() => setMode('confirmDelete')}
              className={secondaryButtonClassName}
            >
              {t.delete.button}
            </button>
          </div>
        )}
      </div>
      {mode === 'confirmDelete' && (
        <div className="mt-3 flex flex-wrap items-center gap-2 rounded-md bg-amber-50 p-3 text-sm text-amber-900">
          <p className="flex-1">{t.delete.confirmation(topic.name)}</p>
          <button
            type="button"
            disabled={remove.isPending}
            onClick={() => remove.mutate(topic.id)}
            className="rounded-md bg-red-700 px-3 py-1.5 font-medium text-white hover:bg-red-600 disabled:opacity-60"
          >
            {t.delete.confirm}
          </button>
          <button
            type="button"
            onClick={() => setMode('view')}
            className={secondaryButtonClassName}
          >
            {t.cancel}
          </button>
        </div>
      )}
      {remove.isError && (
        <p role="alert" className="mt-3 rounded-md bg-red-50 p-3 text-sm text-red-800">
          {t.delete.failed}
        </p>
      )}
    </li>
  )
}

function ErrorMessage({ error }: { error: Error }) {
  return (
    <p role="alert" className="mt-4 rounded-md bg-red-50 p-3 text-sm text-red-800">
      {error instanceof TopicRejectedError ? describeRejection(error.rejection) : t.errors.failed}
    </p>
  )
}

function describeRejection(rejection: TopicRejection): string {
  switch (rejection.code) {
    case 'emptyName':
      return t.errors.emptyName
    case 'duplicateName':
      return t.errors.duplicateName
    case 'notFound':
      return t.errors.notFound
    case 'nameTooLong':
      return t.errors.nameTooLong(rejection.maxNameLength)
  }
}

const inputClassName =
  'rounded-md border border-slate-300 px-3 py-2 font-normal text-slate-900 focus:border-slate-500 focus:outline-none'
const primaryButtonClassName =
  'rounded-md bg-slate-900 px-4 py-2 font-medium text-white hover:bg-slate-700 disabled:opacity-60'
const secondaryButtonClassName =
  'rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50'
