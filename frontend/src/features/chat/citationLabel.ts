import type { Citation } from '../../api/client'
import { strings } from '../../strings'

/** How a chip names a citation: the document and, for paged documents, the page. */
export const citationLabel = (citation: Citation) =>
  strings.chat.citation(citation.documentName, toPage(citation.page))

/** Numbers in the generated schema may also be strings (System.Text.Json's web defaults). */
const toPage = (page: Citation['page']): number | null => (page === null ? null : Number(page))
