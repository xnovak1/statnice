/** Builds tiny PDFs for end-to-end uploads, so no binary fixtures need to be committed. */

/** A one-page PDF with each line set in Helvetica, 14 pt; plain ASCII text only. */
export function pdfWithText(lines: string[]): Buffer {
  return pdfWithPages([lines])
}

/** A line of text and its size in points; a line much larger than the rest is read as a heading. */
export type Line = string | { text: string; size: number }

/** A page's lines, on A4 portrait unless a size in points is given. */
export type PageSpec = Line[] | { width: number; height: number; lines: Line[] }

/** A PDF with one page per entry, each line set in Helvetica (14 pt by default); ASCII text only. */
export function pdfWithPages(pages: PageSpec[]): Buffer {
  return buildPdf(
    pages.map((spec) => {
      const { width, height, lines } = Array.isArray(spec) ? { ...a4, lines: spec } : spec
      const content = lines
        .map((line) => (typeof line === 'string' ? { text: line, size: 14 } : line))
        .map(
          ({ text, size }, i) =>
            `BT /F1 ${size} Tf 72 ${height - 72 - i * 28} Td (${text.replace(/[()\\]/g, '\\$&')}) Tj ET`,
        )
        .join('\n')
      return { width, height, content }
    }),
    '/Font << /F1 3 0 R >>',
  )
}

const a4 = { width: 595, height: 842 }

/** A one-page PDF with a drawn rectangle and no text, like a scan. */
export function pdfWithoutText(): Buffer {
  return buildPdf([{ ...a4, content: '72 300 300 400 re S' }], '')
}

/** Objects 1–3 are the catalog, the page tree and the font; then each page and its content stream. */
function buildPdf(
  pages: { width: number; height: number; content: string }[],
  resources: string,
): Buffer {
  const pageObject = (i: number) => 4 + i * 2
  const objects = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    `<< /Type /Pages /Kids [${pages.map((_, i) => `${pageObject(i)} 0 R`).join(' ')}] /Count ${pages.length} >>`,
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
    ...pages.flatMap(({ width, height, content }, i) => [
      `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${width} ${height}] /Contents ${pageObject(i) + 1} 0 R /Resources << ${resources} >> >>`,
      `<< /Length ${Buffer.byteLength(content)} >>\nstream\n${content}\nendstream`,
    ]),
  ]
  let pdf = '%PDF-1.4\n'
  const offsets: number[] = []
  objects.forEach((object, i) => {
    offsets.push(Buffer.byteLength(pdf))
    pdf += `${i + 1} 0 obj\n${object}\nendobj\n`
  })
  const xref = Buffer.byteLength(pdf)
  pdf += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`
  pdf += offsets.map((offset) => `${String(offset).padStart(10, '0')} 00000 n \n`).join('')
  pdf += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`
  return Buffer.from(pdf, 'latin1')
}
