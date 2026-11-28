import { type FormEvent, useState } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router'
import { strings } from '../../strings'
import { paths } from './paths'
import { LogInRejectedError, useCurrentUser, useLogIn } from './useAuth'

export function LogInPage() {
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const currentUser = useCurrentUser()
  const logIn = useLogIn()
  const navigate = useNavigate()
  const location = useLocation()
  const returnTo = (location.state as { from?: string } | null)?.from ?? paths.admin

  if (currentUser.data?.isAuthenticated) {
    return <Navigate to={returnTo} replace />
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    logIn.mutate(
      { userName, password },
      {
        onSuccess: () => navigate(returnTo, { replace: true }),
        onError: () => setPassword(''),
      },
    )
  }

  return (
    <main className="mx-auto flex max-w-sm flex-col gap-6 px-4 py-16">
      <h1 className="text-2xl font-bold tracking-tight text-slate-900">
        {strings.auth.logInHeading}
      </h1>
      <form
        onSubmit={handleSubmit}
        className="flex flex-col gap-4 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
      >
        {logIn.isError && (
          <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
            {logIn.error instanceof LogInRejectedError
              ? strings.auth.rejected
              : strings.auth.failed}
          </p>
        )}
        <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
          {strings.auth.userName}
          <input
            name="username"
            autoComplete="username"
            required
            value={userName}
            onChange={(event) => setUserName(event.target.value)}
            className="rounded-md border border-slate-300 px-3 py-2 text-base font-normal text-slate-900 focus:border-slate-500 focus:outline-none"
          />
        </label>
        <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
          {strings.auth.password}
          <input
            name="password"
            type="password"
            autoComplete="current-password"
            required
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            className="rounded-md border border-slate-300 px-3 py-2 text-base font-normal text-slate-900 focus:border-slate-500 focus:outline-none"
          />
        </label>
        <button
          type="submit"
          disabled={logIn.isPending}
          className="rounded-md bg-slate-900 px-4 py-2 font-medium text-white hover:bg-slate-700 disabled:opacity-60"
        >
          {logIn.isPending ? strings.auth.loggingIn : strings.auth.logIn}
        </button>
      </form>
    </main>
  )
}
