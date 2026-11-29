/** The app's routes; paths are English like the API (see CLAUDE.md). */
export const paths = {
  home: '/',
  chat: '/chat',
  documents: '/documents',
  document: '/documents/:id',
  logIn: '/login',
  admin: '/admin',
  adminTopics: '/admin/topics',
} as const

/** The viewer of one document, scrolled to `page` when it is given. */
export const documentPath = (id: string, page?: number) =>
  `/documents/${id}${page === undefined ? '' : `?page=${page}`}`
