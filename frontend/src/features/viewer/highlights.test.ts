import { describe, expect, it } from 'vitest'
import { highlightBoxes } from './highlights'

const a4 = { width: 595, height: 842 }

describe('highlightBoxes', () => {
  it("places a region on its page as fractions of the page's size, so it scales with any zoom", () => {
    // A line 297.5 pt wide, 84.2 pt down the page: half the width, a tenth of the height.
    const boxes = highlightBoxes([{ page: 1, x: 59.5, y: 84.2, width: 297.5, height: 42.1 }], 1, a4)

    expect(boxes).toEqual([{ left: 0.1, top: 0.1, width: 0.5, height: 0.05 }])
  })

  it('keeps only the regions on the given page', () => {
    const regions = [
      { page: 1, x: 0, y: 0, width: 595, height: 842 },
      { page: 2, x: 0, y: 421, width: 595, height: 84.2 },
    ]

    expect(highlightBoxes(regions, 2, a4)).toEqual([{ left: 0, top: 0.5, width: 1, height: 0.1 }])
  })

  it("uses each page's own size", () => {
    const letterLandscape = { width: 792, height: 612 }

    const boxes = highlightBoxes(
      [{ page: 3, x: 396, y: 306, width: 79.2, height: 61.2 }],
      3,
      letterLandscape,
    )

    expect(boxes).toEqual([{ left: 0.5, top: 0.5, width: 0.1, height: 0.1 }])
  })

  it('accepts numbers sent as strings by the API', () => {
    const boxes = highlightBoxes(
      [{ page: '1', x: '59.5', y: '84.2', width: '297.5', height: '42.1' }],
      1,
      a4,
    )

    expect(boxes).toEqual([{ left: 0.1, top: 0.1, width: 0.5, height: 0.05 }])
  })
})
