import type { RouteObject } from 'react-router'
import { Layout } from './Layout'
import { AdminDocumentsPage } from './features/admin/AdminDocumentsPage'
import { AdminTopicsPage } from './features/admin/AdminTopicsPage'
import { ChatPage } from './features/chat/ChatPage'
import { QuizPage } from './features/quiz/QuizPage'
import { DocumentsPage } from './features/documents/DocumentsPage'
import { DocumentPage } from './features/viewer/DocumentPage'
import { LogInPage } from './features/auth/LogInPage'
import { RequireAdmin } from './features/auth/RequireAdmin'
import { paths } from './paths'
import { HomePage } from './features/home/HomePage'

export const routes: RouteObject[] = [
  {
    element: <Layout />,
    children: [
      { path: paths.home, element: <HomePage /> },
      { path: paths.chat, element: <ChatPage /> },
      { path: paths.quiz, element: <QuizPage /> },
      { path: paths.documents, element: <DocumentsPage /> },
      { path: paths.document, element: <DocumentPage /> },
      { path: paths.logIn, element: <LogInPage /> },
      {
        element: <RequireAdmin />,
        children: [
          { path: paths.admin, element: <AdminDocumentsPage /> },
          { path: paths.adminTopics, element: <AdminTopicsPage /> },
        ],
      },
    ],
  },
]
