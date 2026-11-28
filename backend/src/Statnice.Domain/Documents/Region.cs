namespace Statnice.Domain.Documents;

/// <summary>
/// A rectangle on a PDF page, in PDF points with the origin at the page's top-left corner
/// (y grows downwards, as on screen), so the viewer can draw highlights over the rendered page.
/// <see cref="Page"/> is 1-based.
/// </summary>
public sealed record Region(int Page, double X, double Y, double Width, double Height);
