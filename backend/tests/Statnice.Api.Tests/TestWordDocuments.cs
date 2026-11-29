using System.IO.Compression;
using System.Security;
using System.Text;

namespace Statnice.Api.Tests;

/// <summary>Builds small Word documents for upload tests.</summary>
public static class TestWordDocuments
{
    /// <summary>
    /// A <c>.docx</c> whose pages are lists of paragraphs with the given font size, separated by page breaks.
    /// </summary>
    public static byte[] Docx(params (double FontSize, string Text)[][] pages)
    {
        var body = string.Join(
            """<w:p><w:r><w:br w:type="page"/></w:r></w:p>""",
            pages.Select(paragraphs => string.Concat(paragraphs.Select(p =>
                $"""<w:p><w:r><w:rPr><w:sz w:val="{p.FontSize * 2}"/></w:rPr><w:t xml:space="preserve">{SecurityElement.Escape(p.Text)}</w:t></w:r></w:p>"""))));

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                </Types>
                """);
            Add(zip, "_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                </Relationships>
                """);
            Add(zip, "word/document.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>{body}</w:body></w:document>
                """);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// A Word 97–2003 <c>.doc</c> made with LibreOffice from the same content as
    /// <c>Docx([(20, "Graphs"), (12, "A graph is a set of vertices joined by edges.")], [(20, "Trees"), (12, "A tree is a connected graph without cycles.")])</c>.
    /// </summary>
    public static byte[] GraphsDoc() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "graphs.doc"));

    private static void Add(ZipArchive zip, string path, string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }
}
