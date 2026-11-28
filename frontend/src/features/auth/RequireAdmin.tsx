import { Navigate, Outlet, useLocation } from 'react-router'
import { strings } from '../../strings'
import { paths } from '../../paths'
import { useCurrentUser } from './useAuth'

/** Guards admin routes: a logged-out visitor is sent to the log-in page and comes back after logging in. */
export function RequireAdmin() {
  const currentUser = useCurrentUser()
  const location = useLocation()

  if (currentUser.isPending) {
    return <p className="px-4 py-16 text-center text-slate-500">{strings.auth.checking}</p>
  }
  if (!currentUser.data?.isAuthenticated) {
    return <Navigate to={paths.logIn} replace state={{ from: location.pathname }} />
  }
  return <Outlet />
}
