import type { Emphasis, Nodes, PhrasingContent, Root, Text } from 'mdast'

/** `[n]` or `[n, m, …]`, the citation markers the backend leaves in an answer (ADR-0003). */
const marker = /\[(\d+(?:\s*,\s*\d+)*)\]/g

/** The attribute that carries a citation's number on the `<cite>` element. */
export const citationNumberAttribute = 'data-citation'

/**
 * A remark plugin that turns each number of a citation marker in the answer's text into a `<cite>`
 * element, which the answer renders as a chip. Code is left alone: it is not text in Markdown's tree.
 */
export function remarkCitations() {
  return (tree: Root) => {
    replaceIn(tree)
  }
}

function replaceIn(node: Nodes) {
  if (!('children' in node)) return
  const children: Nodes[] = []
  for (const child of node.children) {
    if (child.type === 'text') {
      children.push(...splitText(child))
    } else {
      replaceIn(child)
      children.push(child)
    }
  }
  node.children = children as typeof node.children
}

function splitText(node: Text): PhrasingContent[] {
  const parts: PhrasingContent[] = []
  let last = 0
  for (const match of node.value.matchAll(marker)) {
    if (match.index > last) parts.push({ type: 'text', value: node.value.slice(last, match.index) })
    for (const number of match[1].split(',').map((n) => Number(n.trim()))) {
      parts.push(citation(number))
    }
    last = match.index + match[0].length
  }
  if (parts.length === 0) return [node]
  if (last < node.value.length) parts.push({ type: 'text', value: node.value.slice(last) })
  return parts
}

function citation(number: number): Emphasis {
  return {
    type: 'emphasis',
    children: [{ type: 'text', value: `[${number}]` }],
    data: { hName: 'cite', hProperties: { [citationNumberAttribute]: number } },
  }
}
