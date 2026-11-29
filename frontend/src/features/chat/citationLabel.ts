import type { Citation } from '../../api/client'
import { strings } from '../../strings'

/** How a chip names a citation: the document and the page of a PDF, or the section of an HTML document. */
export const citationLabel = (citation: Citation) =>
  strings.chat.citation(citation.documentName, toPage(citation.page), citation.heading)

/** Numbers in the generated schema may also be strings (System.Text.Json's web defaults). */
const toPage = (page: Citation['page']): number | null => (page === null ? null : Number(page))
