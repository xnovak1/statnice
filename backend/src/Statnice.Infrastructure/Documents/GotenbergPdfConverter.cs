using System.Net;
using System.Net.Http.Headers;
using Statnice.Application.Documents;

namespace Statnice.Infrastructure.Documents;

/// <summary>
/// Converts Word files to PDF with Gotenberg's LibreOffice route. The <see cref="HttpClient"/>'s base
/// address is Gotenberg's (<see cref="GotenbergOptions.BaseUrl"/>).
/// </summary>
internal sealed class GotenbergPdfConverter(HttpClient http) : IPdfConverter
{
    private static readonly Uri ConvertUri = new("forms/libreoffice/convert", UriKind.Relative);

    public async Task<byte[]> ConvertAsync(ReadOnlyMemory<byte> content, string fileName, CancellationToken cancellationToken)
    {
        using var form = new MultipartFormDataContent();
        var file = new ReadOnlyMemoryContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        // LibreOffice picks the import filter by the extension; the name itself does not matter.
        form.Add(file, "files", $"document{Path.GetExtension(fileName).ToLowerInvariant()}");

        HttpResponseMessage response;
        try
        {
            response = await http.PostAsync(ConvertUri, form, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Unreachable, timed out (the resilience handler's timeouts) or the circuit is open.
            throw new PdfConversionException("Gotenberg could not be reached or did not answer in time.", exception);
        }

        using (response)
        {
            // Gotenberg answers 400 when LibreOffice cannot read the file.
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                throw new UnreadableDocumentException(await response.Content.ReadAsStringAsync(cancellationToken));
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new PdfConversionException($"Gotenberg answered {(int)response.StatusCode} {response.ReasonPhrase}.");
            }

            return await response.Content.ReadAsByteArrayAsync(cancellationToken);
        }
    }
}
