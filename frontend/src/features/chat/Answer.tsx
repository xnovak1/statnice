import type { ComponentProps } from 'react'
import Markdown from 'react-markdown'
import type { Citation } from '../../api/client'
import { strings } from '../../strings'
import { citationNumberAttribute, remarkCitations } from './remarkCitations'

/**
 * The answer's Markdown, with raw HTML skipped (never rendered) and each `[n]` shown as a chip naming
 * the cited document and page. Until the citations arrive, a chip shows just its number.
 */
export function Answer({ text, citations }: { text: string; citations: Citation[] }) {
  return (
    <Markdown
      skipHtml
      remarkPlugins={[remarkCitations]}
      components={{
        cite: (props) => (
          <CitationChip
            number={Number((props as Record<string, unknown>)[citationNumberAttribute])}
            citations={citations}
          />
        ),
        p: (props: ComponentProps<'p'>) => <p className="my-2 first:mt-0 last:mb-0" {...props} />,
        ul: (props: ComponentProps<'ul'>) => <ul className="my-2 list-disc pl-6" {...props} />,
        ol: (props: ComponentProps<'ol'>) => <ol className="my-2 list-decimal pl-6" {...props} />,
        code: (props: ComponentProps<'code'>) => (
          <code className="rounded bg-slate-100 px-1 py-0.5 font-mono text-sm" {...props} />
        ),
      }}
    >
      {text}
    </Markdown>
  )
}

function CitationChip({ number, citations }: { number: number; citations: Citation[] }) {
  const citation = citations.find((c) => c.number === number)
  const label = citation
    ? strings.chat.citation(citation.documentName, toPage(citation.page))
    : `[${number}]`
  return (
    <cite
      title={citation?.heading ?? undefined}
      className="mx-0.5 inline-flex items-center rounded-full border border-indigo-200 bg-indigo-50 px-2 py-0.5 align-baseline text-xs font-medium text-indigo-800 not-italic"
    >
      {label}
    </cite>
  )
}

/** Numbers in the generated schema may also be strings (System.Text.Json's web defaults). */
const toPage = (page: Citation['page']): number | null => (page === null ? null : Number(page))
