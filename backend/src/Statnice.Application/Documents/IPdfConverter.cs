namespace Statnice.Application.Documents;

/// <summary>Converts a document of another format, such as a Word file, to PDF.</summary>
public interface IPdfConverter
{
    /// <param name="content">The file's content.</param>
    /// <param name="fileName">The file's name; its extension tells the converter the format.</param>
    /// <param name="cancellationToken">Cancels the conversion.</param>
    /// <returns>The converted PDF.</returns>
    /// <exception cref="UnreadableDocumentException">The file is not a valid document of its format.</exception>
    /// <exception cref="PdfConversionException">The converter is unavailable or failed for another reason.</exception>
    Task<byte[]> ConvertAsync(ReadOnlyMemory<byte> content, string fileName, CancellationToken cancellationToken);
}

/// <summary>The conversion to PDF failed for a reason other than the file itself, e.g. the converter is down.</summary>
public sealed class PdfConversionException(string message, Exception? innerException = null)
    : Exception(message, innerException);
