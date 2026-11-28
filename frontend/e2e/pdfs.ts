/** Builds tiny PDFs for end-to-end uploads, so no binary fixtures need to be committed. */

/** A one-page PDF with each line set in Helvetica, 14 pt; plain ASCII text only. */
export function pdfWithText(lines: string[]): Buffer {
  const text = lines
    .map(
      (line, i) => `BT /F1 14 Tf 72 ${770 - i * 24} Td (${line.replace(/[()\\]/g, '\\$&')}) Tj ET`,
    )
    .join('\n')
  return buildPdf(text, '/Font << /F1 5 0 R >>')
}

/** A one-page PDF with a drawn rectangle and no text, like a scan. */
export function pdfWithoutText(): Buffer {
  return buildPdf('72 300 300 400 re S', '')
}

function buildPdf(content: string, resources: string): Buffer {
  const objects = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << ${resources} >> >>`,
    `<< /Length ${Buffer.byteLength(content)} >>\nstream\n${content}\nendstream`,
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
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
