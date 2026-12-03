using Microsoft.Extensions.Options;
using Statnice.Application.Documents;
using Statnice.Application.Documents.Processing;
using Statnice.Domain.Documents;
using Statnice.Domain.Topics;

namespace Statnice.Application.Tests.Documents;

/// <summary>The upload use case (F2, L3): it stores the original, queues a processing job and answers at once.</summary>
public sealed class UploadDocumentTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryDocuments _documents = new();
    private readonly InMemoryFiles _files = new();
    private readonly InMemoryTopics _topics = new();

    [Fact]
    public async Task The_upload_answers_with_the_document_as_accepted_even_when_the_worker_has_already_processed_it()
    {
        // The worker is woken by the enqueue and may finish before the upload builds its answer.
        var queue = new ProcessingAtOnceQueue(_documents);

        var result = await Handler(queue).HandleAsync(Pdf("Grafy.pdf"), [], Ct);

        var uploaded = Assert.IsType<UploadResult.Uploaded>(result);
        Assert.Equal(DocumentStatus.Processing, uploaded.Document.Document.Status);
        Assert.Equal(DocumentStatus.Ready, _documents.Stored[uploaded.Document.Document.Id].Status);
    }

    [Fact]
    public async Task The_accepted_document_has_its_topics_ordered_by_name()
    {
        var logika = ExamTopic.Create("Logika");
        var algebra = ExamTopic.Create("Algebra");
        _topics.Topics.AddRange([logika, algebra]);

        var result = await Handler(new InMemoryQueue(_documents)).HandleAsync(Pdf("Grafy.pdf"), [logika.Id, algebra.Id], Ct);

        var uploaded = Assert.IsType<UploadResult.Uploaded>(result);
        Assert.Equal(["Algebra", "Logika"], uploaded.Document.Document.Topics.Select(t => t.Name));
        Assert.Equal([$"staging/{uploaded.Document.Document.Id:N}.pdf"], _files.Keys);
    }

    private static UploadedFile Pdf(string name) =>
        new(name, 8, new MemoryStream("%PDF-1.7"u8.ToArray()));

    private UploadDocumentHandler Handler(IProcessingJobs queue) =>
        new(
            _documents,
            _topics,
            _files,
            queue,
            new OutdatedDocuments(_documents, DocumentFakes.Indexer(Now)),
            Options.Create(new UploadOptions { MaxFileSizeMegabytes = 1 }),
            new FixedClock(Now));

    /// <summary>Saves the document and its job, and a worker processes it before EnqueueAsync returns.</summary>
    private sealed class ProcessingAtOnceQueue(InMemoryDocuments documents) : IProcessingJobs
    {
        private Document? _added;

        public Task EnqueueAsync(ProcessingJob job, CancellationToken cancellationToken)
        {
            // What the database holds after the worker's own scope finished: a separate, ready copy.
            var pending = documents.Pending.Single(d => d.Id == job.DocumentId);
            var stored = Document.Upload(pending.Name, pending.OriginalFormat, pending.SizeBytes, pending.UploadedAt);
            stored.MarkReady(new ProcessingSettings("fake/model", 100, 0));
            documents.Stored[job.DocumentId] = Clone(pending.Id, stored);
            _added = pending;
            return Task.CompletedTask;
        }

        public Task<ProcessingJob?> ClaimNextAsync(DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken) =>
            Task.FromResult<ProcessingJob?>(null);

        public Task<JobCompletion> CompleteAsync(
            ProcessingJob claim, Document? document, IReadOnlyCollection<Chunk> chunks, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ReleaseAsync(ProcessingJob claim, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> RenewLeaseAsync(ProcessingJob claim, DateTimeOffset leaseUntil, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> RetryLaterAsync(
            ProcessingJob claim, DateTimeOffset availableAt, DocumentFailure? failure, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        /// <summary>A copy of <paramref name="document"/> under the id of the uploaded one.</summary>
        private static Document Clone(Guid id, Document document)
        {
            typeof(Document).GetProperty(nameof(Document.Id))!.SetValue(document, id);
            return document;
        }
    }
}
