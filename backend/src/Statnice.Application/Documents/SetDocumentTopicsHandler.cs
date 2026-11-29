using Statnice.Application.Documents.Processing;
using Statnice.Application.Topics;

namespace Statnice.Application.Documents;

/// <summary>Use case: the admin changes which exam topics a document belongs to (F6).</summary>
public sealed class SetDocumentTopicsHandler(
    IDocumentRepository documents, IExamTopicRepository topics, OutdatedDocuments outdated)
{
    public async Task<SetDocumentTopicsResult> HandleAsync(
        Guid documentId, IReadOnlyCollection<Guid> topicIds, CancellationToken cancellationToken)
    {
        var document = await documents.FindForUpdateAsync(documentId, cancellationToken);
        if (document is null)
        {
            return new SetDocumentTopicsResult.NotFound();
        }

        var assigned = await TopicAssignment.FindAllAsync(topics, topicIds, cancellationToken);
        if (assigned is null)
        {
            return new SetDocumentTopicsResult.UnknownTopic();
        }

        document.AssignTopics(assigned);
        await documents.SaveAsync(cancellationToken);
        return new SetDocumentTopicsResult.Updated(outdated.ForAdmin((await documents.FindAsync(documentId, cancellationToken))!));
    }
}

public abstract record SetDocumentTopicsResult
{
    private SetDocumentTopicsResult()
    {
    }

    /// <summary>The document as stored, with its topics ordered by name.</summary>
    public sealed record Updated(AdminDocument Document) : SetDocumentTopicsResult;

    public sealed record NotFound : SetDocumentTopicsResult;

    /// <summary>One of the topics does not exist; the document's topics did not change.</summary>
    public sealed record UnknownTopic : SetDocumentTopicsResult;
}
