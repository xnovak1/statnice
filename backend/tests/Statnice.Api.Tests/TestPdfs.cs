using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Statnice.Api.Tests;

/// <summary>Builds small PDFs for upload tests.</summary>
public static class TestPdfs
{
    /// <summary>A4 page height in PDF points; text positions below are measured from the page's bottom edge.</summary>
    public const double PageHeight = 842;

    /// <summary>Each page is a list of lines drawn top to bottom with the given font size, from x = 72.</summary>
    public static byte[] WithText(params (double FontSize, string Text)[][] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var lines in pages)
        {
            var page = builder.AddPage(PageSize.A4);
            var baseline = PageHeight - 72;
            foreach (var (fontSize, text) in lines)
            {
                page.AddText(text, fontSize, new PdfPoint(72, baseline), font);
                baseline -= fontSize * 1.5;
            }
        }

        return builder.Build();
    }

    /// <summary>A page with a drawn rectangle and no text, like a scan.</summary>
    public static byte[] WithoutText()
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(PageSize.A4);
        page.DrawRectangle(new PdfPoint(72, 72), 300, 400);
        return builder.Build();
    }
}
