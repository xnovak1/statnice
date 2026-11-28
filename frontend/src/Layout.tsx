import { Outlet } from 'react-router'
import { AccountBar } from './features/auth/AccountBar'

export function Layout() {
  return (
    <>
      <AccountBar />
      <Outlet />
    </>
  )
}
