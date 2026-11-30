using Microsoft.Extensions.Logging.Abstractions;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Domain.Documents;

namespace Statnice.Application.Tests.Documents;

/// <summary>
/// The background worker's use case (L3): it claims the next processing job, turns the staged upload into the
/// canonical file, indexes it and completes the job. Every port is an in-memory fake; extracted text is one
/// paragraph per line of the file, and a file starting with "broken" cannot be read.
/// </summary>
public sealed class ProcessDocumentJobTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryDocuments _documents = new();
    private readonly InMemoryQueue _queue = new();
    private readonly InMemoryFiles _files = new();
    private readonly FakeConverter _converter = new();

    [Fact]
    public async Task Without_a_job_there_is_nothing_to_run()
    {
        Assert.False(await Handler().RunNextAsync(Ct));
    }

    [Fact]
    public async Task A_pdf_is_stored_as_the_canonical_file_indexed_and_its_job_completed()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");

        Assert.True(await Handler().RunNextAsync(Ct));

        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal(["Graphs have vertices."], _documents.Chunks[document.Id].Select(c => c.Text));
        Assert.Equal([$"documents/{document.Id:N}.pdf"], _files.Keys);
        Assert.Empty(_queue.Jobs);
    }

    [Fact]
    public async Task A_word_file_is_converted_and_only_the_pdf_is_kept_with_its_size()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");

        await Handler().RunNextAsync(Ct);

        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal([$"documents/{document.Id:N}.pdf"], _files.Keys);
        Assert.Equal("PDF of Trees have no cycles.", _files.Text($"documents/{document.Id:N}.pdf"));
        Assert.Equal("PDF of Trees have no cycles.".Length, document.SizeBytes);
        Assert.Equal(["PDF of Trees have no cycles."], _documents.Chunks[document.Id].Select(c => c.Text));
    }

    [Fact]
    public async Task An_html_file_is_stored_sanitized()
    {
        var document = Upload("Grafy.html", DocumentFormat.Html, "Forests are graphs.");

        await Handler().RunNextAsync(Ct);

        Assert.Equal([$"documents/{document.Id:N}.html"], _files.Keys);
        Assert.Equal("sanitized Forests are graphs.", _files.Text($"documents/{document.Id:N}.html"));
    }

    [Theory]
    [InlineData("broken.pdf", DocumentFormat.Pdf, DocumentFailure.InvalidPdf)]
    [InlineData("broken.docx", DocumentFormat.Word, DocumentFailure.InvalidWord)]
    [InlineData("broken.html", DocumentFormat.Html, DocumentFailure.InvalidHtml)]
    public async Task An_unreadable_file_ends_failed_with_the_reason_and_nothing_stored(
        string name, DocumentFormat format, DocumentFailure failure)
    {
        var document = Upload(name, format, "broken file");

        await Handler().RunNextAsync(Ct);

        Assert.Equal((DocumentStatus.Failed, failure), (document.Status, document.Failure));
        Assert.Empty(_files.Keys);
        Assert.Empty(_queue.Jobs);
    }

    [Fact]
    public async Task A_word_file_the_converter_cannot_convert_ends_failed_with_conversion_failed()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        _converter.Unavailable = true;

        await Handler().RunNextAsync(Ct);

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.ConversionFailed), (document.Status, document.Failure));
        Assert.Empty(_queue.Jobs);
    }

    [Fact]
    public async Task A_file_without_text_ends_failed_with_no_extractable_text_and_keeps_its_canonical_file()
    {
        var document = Upload("scan.pdf", DocumentFormat.Pdf, "");

        await Handler().RunNextAsync(Ct);

        Assert.Equal((DocumentStatus.Failed, DocumentFailure.NoExtractableText), (document.Status, document.Failure));
        Assert.Equal([$"documents/{document.Id:N}.pdf"], _files.Keys);
    }

    [Fact]
    public async Task A_job_interrupted_after_storing_the_canonical_file_indexes_that_file_when_run_again()
    {
        var document = Upload("Grafy.docx", DocumentFormat.Word, "Trees have no cycles.");
        _files.Delete($"staging/{document.Id:N}.docx");
        _files.Put($"documents/{document.Id:N}.pdf", "PDF of Trees have no cycles.");

        await Handler().RunNextAsync(Ct);

        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal(["PDF of Trees have no cycles."], _documents.Chunks[document.Id].Select(c => c.Text));
        Assert.Equal(0, _converter.Calls);
    }

    [Fact]
    public async Task A_job_whose_document_was_deleted_completes_without_doing_anything()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        _documents.Stored.Remove(document.Id);

        Assert.True(await Handler().RunNextAsync(Ct));

        Assert.Empty(_queue.Jobs);
        Assert.DoesNotContain(document.Id, _documents.Chunks.Keys);
    }

    [Fact]
    public async Task A_job_cancelled_because_the_app_stops_goes_back_to_the_queue_unfinished()
    {
        var document = Upload("Grafy.pdf", DocumentFormat.Pdf, "Graphs have vertices.");
        using var stopping = new CancellationTokenSource();
        var embeddings = new FakeEmbeddings { OnCall = stopping.Cancel };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Handler(embeddings).RunNextAsync(stopping.Token));

        Assert.Equal(DocumentStatus.Processing, document.Status);
        var job = Assert.Single(_queue.Jobs);
        Assert.Null(job.LeaseUntil);
    }

    private Document Upload(string name, DocumentFormat format, string text)
    {
        var document = Document.Upload(name, format, text.Length, Now);
        _files.Put(DocumentFiles.StagingKey(document), text);
        _documents.Add(document);
        _documents.Stored[document.Id] = document;
        _queue.Jobs.Add(ProcessingJob.Process(document, Now));
        return document;
    }

    private ProcessDocumentJobHandler Handler(FakeEmbeddings? embeddings = null) =>
        new(
            _queue, _documents, _files, new LineExtractor(), _converter, DocumentFakes.Indexer(Now, embeddings), new FixedClock(Now),
            NullLogger<ProcessDocumentJobHandler>.Instance);
}
