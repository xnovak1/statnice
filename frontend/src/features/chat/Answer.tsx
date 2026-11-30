import { type ComponentProps, useMemo } from 'react'
import Markdown, { type Components } from 'react-markdown'
import type { Citation } from '../../api/client'
import { strings } from '../../strings'
import { citationLabel } from './citationLabel'
import { citationNumberAttribute, remarkCitations } from './remarkCitations'

/**
 * The answer's Markdown, with raw HTML skipped (never rendered) and each `[n]` shown as a chip naming
 * the cited document and page, which opens the citation when clicked. Until the citations arrive, a chip
 * shows just its number.
 */
export function Answer({
  text,
  citations,
  onOpenCitation,
}: {
  text: string
  citations: Citation[]
  onOpenCitation: (citation: Citation) => void
}) {
  // Stable while the citations are, so a re-render of the page does not remount (and detach) the chips.
  const components = useMemo<Components>(
    () => ({
      cite: (props) => (
        <CitationChip
          number={Number((props as Record<string, unknown>)[citationNumberAttribute])}
          citations={citations}
          onOpen={onOpenCitation}
        />
      ),
      p: (props: ComponentProps<'p'>) => <p className="my-2 first:mt-0 last:mb-0" {...props} />,
      ul: (props: ComponentProps<'ul'>) => <ul className="my-2 list-disc pl-6" {...props} />,
      ol: (props: ComponentProps<'ol'>) => <ol className="my-2 list-decimal pl-6" {...props} />,
      code: (props: ComponentProps<'code'>) => (
        <code className="rounded bg-slate-100 px-1 py-0.5 font-mono text-sm" {...props} />
      ),
    }),
    [citations, onOpenCitation],
  )

  return (
    <Markdown skipHtml remarkPlugins={remarkPlugins} components={components}>
      {text}
    </Markdown>
  )
}

const remarkPlugins = [remarkCitations]

function CitationChip({
  number,
  citations,
  onOpen,
}: {
  number: number
  citations: Citation[]
  onOpen: (citation: Citation) => void
}) {
  const citation = citations.find((c) => c.number === number)
  const className =
    'mx-0.5 inline-flex items-center rounded-full border border-indigo-200 bg-indigo-50 px-2 py-0.5 align-baseline text-xs font-medium text-indigo-800 not-italic'
  if (!citation) return <cite className={className}>{`[${number}]`}</cite>

  const label = citationLabel(citation)
  return (
    <cite className="not-italic">
      <button
        type="button"
        title={citation.heading ?? undefined}
        aria-label={strings.viewer.openCitation(label)}
        onClick={() => onOpen(citation)}
        className={`${className} cursor-pointer hover:border-indigo-400 hover:bg-indigo-100`}
      >
        {label}
      </button>
    </cite>
  )
}
