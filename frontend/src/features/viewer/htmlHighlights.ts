/** The attribute the backend puts on each block of an HTML document's text; chunks point to its values. */
const anchorAttribute = 'data-anchor'
/** Marks the cited elements, for the style sheet below. */
const citedAttribute = 'data-cited'
const styleAttribute = 'data-citation-highlight'

const highlightStyle = `[${citedAttribute}] {
  background-color: rgb(250 204 21 / 0.35);
  outline: 2px solid rgb(234 179 8 / 0.8);
  outline-offset: 2px;
  border-radius: 2px;
  scroll-margin: 2rem;
}`

/**
 * Highlights the elements of an HTML document (in the viewer's frame) that a citation's anchors name,
 * removing an earlier highlight (F4). Anchors are compared as values, never used as selectors.
 * Returns the first cited element, to scroll to, or `null` when the document has none of them.
 */
export function highlightAnchors(document: Document, anchors: readonly string[]): Element | null {
  for (const element of Array.from(document.querySelectorAll(`[${citedAttribute}]`))) {
    element.removeAttribute(citedAttribute)
  }
  if (document.head.querySelector(`style[${styleAttribute}]`) === null) {
    const style = document.createElement('style')
    style.setAttribute(styleAttribute, '')
    style.textContent = highlightStyle
    document.head.append(style)
  }

  const wanted = new Set(anchors)
  const cited = Array.from(document.querySelectorAll(`[${anchorAttribute}]`)).filter((element) =>
    wanted.has(element.getAttribute(anchorAttribute) ?? ''),
  )
  for (const element of cited) element.setAttribute(citedAttribute, '')
  return cited[0] ?? null
}
