/** The app's routes; paths are English like the API (see CLAUDE.md). */
export const paths = {
  /** The chat is the home page. */
  chat: '/',
  /** The chat's address before it became the home page; redirects to `chat`. */
  legacyChat: '/chat',
  quiz: '/quiz',
  documents: '/documents',
  document: '/documents/:id',
  logIn: '/login',
  admin: '/admin',
  adminTopics: '/admin/topics',
} as const

/** The viewer of one document; `?page=n` opens it at a page. */
export const documentPath = (id: string) => paths.document.replace(':id', id)
