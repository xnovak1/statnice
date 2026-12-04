import { NavLink, Outlet } from 'react-router'
import { AccountBar } from './features/auth/AccountBar'
import { useCurrentUser } from './features/auth/useAuth'
import { paths } from './paths'
import { strings } from './strings'

const navLinkClassName = ({ isActive }: { isActive: boolean }) =>
  `rounded-md px-3 py-1.5 font-medium ${isActive ? 'bg-slate-100 text-slate-900' : 'text-slate-600 hover:text-slate-900'}`

export function Layout() {
  const currentUser = useCurrentUser()

  return (
    <>
      <header className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-200 bg-white px-4 py-2 text-sm">
        <nav aria-label={strings.nav.label} className="flex items-center gap-1">
          <NavLink to={paths.chat} end className="mr-2 text-base font-bold text-slate-900">
            {strings.appName}
          </NavLink>
          <NavLink to={paths.chat} end className={navLinkClassName}>
            {strings.nav.chat}
          </NavLink>
          <NavLink to={paths.quiz} className={navLinkClassName}>
            {strings.nav.quiz}
          </NavLink>
          <NavLink to={paths.documents} className={navLinkClassName}>
            {strings.nav.documents}
          </NavLink>
          {currentUser.data?.isAuthenticated && (
            <>
              <NavLink to={paths.admin} end className={navLinkClassName}>
                {strings.nav.admin}
              </NavLink>
              <NavLink to={paths.adminTopics} className={navLinkClassName}>
                {strings.nav.adminTopics}
              </NavLink>
            </>
          )}
        </nav>
        <AccountBar />
      </header>
      <Outlet />
    </>
  )
}
