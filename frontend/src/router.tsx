import type { RouteObject } from 'react-router'
import { Layout } from './Layout'
import { AdminPage } from './features/admin/AdminPage'
import { LogInPage } from './features/auth/LogInPage'
import { RequireAdmin } from './features/auth/RequireAdmin'
import { paths } from './features/auth/paths'
import { HomePage } from './features/home/HomePage'

export const routes: RouteObject[] = [
  {
    element: <Layout />,
    children: [
      { path: paths.home, element: <HomePage /> },
      { path: paths.logIn, element: <LogInPage /> },
      {
        element: <RequireAdmin />,
        children: [{ path: paths.admin, element: <AdminPage /> }],
      },
    ],
  },
]
