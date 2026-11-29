import type { components } from '../../api/schema'

export type Region = components['schemas']['RegionResponse']

/** A page's size in PDF points, at zoom 1. */
export type PageSize = { width: number; height: number }

/** Where a highlight goes on a page, as fractions (0–1) of the page's width and height. */
export type HighlightBox = { left: number; top: number; width: number; height: number }

/**
 * The boxes to highlight on one page. Regions are in PDF points from the page's top-left corner
 * (see `RegionResponse`), so as fractions of the page's own size they line up with the rendered text
 * at every zoom level and on pages of any size.
 */
export function highlightBoxes(
  regions: readonly Region[],
  pageNumber: number,
  page: PageSize,
): HighlightBox[] {
  return regions
    .filter((region) => Number(region.page) === pageNumber)
    .map((region) => ({
      left: Number(region.x) / page.width,
      top: Number(region.y) / page.height,
      width: Number(region.width) / page.width,
      height: Number(region.height) / page.height,
    }))
}
