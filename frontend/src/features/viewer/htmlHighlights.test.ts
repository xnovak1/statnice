import { describe, expect, it } from 'vitest'
import { highlightAnchors } from './htmlHighlights'

const parse = (html: string) => new DOMParser().parseFromString(html, 'text/html')

const page = () =>
  parse(`<!DOCTYPE html><html><head></head><body>
    <h1 data-anchor="a1">Grafy</h1><p data-anchor="a2">Graf.</p>
    <h2 data-anchor="a3">Stromy</h2><p data-anchor="a4">Strom.</p>
  </body></html>`)

const highlighted = (document: Document) =>
  Array.from(document.querySelectorAll('[data-cited]')).map((e) => e.textContent)

describe('highlightAnchors', () => {
  it('marks the cited elements and returns the first, to scroll to', () => {
    const document = page()

    const first = highlightAnchors(document, ['a3', 'a4'])

    expect(highlighted(document)).toEqual(['Stromy', 'Strom.'])
    expect(first?.textContent).toBe('Stromy')
  })

  it('styles the marked elements from a style sheet of its own', () => {
    const document = page()

    highlightAnchors(document, ['a2'])
    highlightAnchors(document, ['a2'])

    const sheets = document.head.querySelectorAll('style[data-citation-highlight]')
    expect(sheets).toHaveLength(1)
    expect(sheets[0].textContent).toContain('[data-cited]')
  })

  it('moves the highlight when another passage is cited', () => {
    const document = page()

    highlightAnchors(document, ['a1'])
    highlightAnchors(document, ['a4'])

    expect(highlighted(document)).toEqual(['Strom.'])
  })

  it('ignores anchors the document does not have', () => {
    const document = page()

    expect(highlightAnchors(document, ['a9'])).toBeNull()
    expect(highlighted(document)).toEqual([])
  })

  it('does not let an anchor act as a selector', () => {
    const document = page()

    expect(highlightAnchors(document, ['"], *, ["'])).toBeNull()
    expect(highlighted(document)).toEqual([])
  })
})
