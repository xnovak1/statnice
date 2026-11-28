import { strings } from '../../strings'
import { useCurrentUser, useLogOut } from './useAuth'

/** Shows the logged-in admin and a log-out control; visitors see nothing. */
export function AccountBar() {
  const currentUser = useCurrentUser()
  const logOut = useLogOut()

  if (!currentUser.data?.isAuthenticated) {
    return null
  }

  return (
    <div className="flex items-center justify-end gap-3 border-b border-slate-200 bg-white px-4 py-2 text-sm">
      <span className="text-slate-600">
        {strings.auth.account(currentUser.data.userName ?? '')}
      </span>
      <button
        type="button"
        disabled={logOut.isPending}
        onClick={() => logOut.mutate()}
        className="rounded-md border border-slate-300 px-3 py-1 font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-60"
      >
        {strings.auth.logOut}
      </button>
    </div>
  )
}
