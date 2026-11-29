using System.Net;
using System.Net.Http.Json;
using static Statnice.Api.Tests.DocumentApi;
using static Statnice.Api.Tests.TopicApi;

namespace Statnice.Api.Tests;

public sealed class TopicsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_admin_creates_topics_and_visitors_list_them_by_name()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        var created = await CreateTopicAsync(admin, "  Lineární algebra ");
        await CreatedTopicAsync(admin, "Grafy");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var topic = await created.Content.ReadFromJsonAsync<TopicBody>(Ct);
        Assert.Equal("Lineární algebra", topic!.Name);
        using var visitor = factory.CreateBrowserClient();
        var listed = await ListTopicsAsync(visitor);
        Assert.Equal(["Grafy", "Lineární algebra"], listed.Select(t => t.Name));
        Assert.Contains(topic, listed);
    }

    [Fact]
    public async Task The_admin_renames_a_topic()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var topic = await CreatedTopicAsync(admin, "Grafy");

        var renamed = await RenameTopicAsync(admin, topic.Id, "Teorie grafů");

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(topic with { Name = "Teorie grafů" }, await renamed.Content.ReadFromJsonAsync<TopicBody>(Ct));
        Assert.Equal([topic with { Name = "Teorie grafů" }], await ListTopicsAsync(admin));
    }

    [Fact]
    public async Task A_topic_can_be_renamed_to_its_own_name_in_another_case()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var topic = await CreatedTopicAsync(admin, "grafy");

        var renamed = await RenameTopicAsync(admin, topic.Id, "Grafy");

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(["Grafy"], (await ListTopicsAsync(admin)).Select(t => t.Name));
    }

    [Theory]
    [InlineData("Grafy")]
    [InlineData(" GRAFY ")]
    public async Task Creating_or_renaming_to_a_name_another_topic_has_is_rejected(string duplicate)
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        await CreatedTopicAsync(admin, "Grafy");
        var other = await CreatedTopicAsync(admin, "Algebra");

        await AssertRejectedAsync(await CreateTopicAsync(admin, duplicate), HttpStatusCode.Conflict, "duplicateName");
        await AssertRejectedAsync(await RenameTopicAsync(admin, other.Id, duplicate), HttpStatusCode.Conflict, "duplicateName");

        Assert.Equal(["Algebra", "Grafy"], (await ListTopicsAsync(admin)).Select(t => t.Name));
    }

    [Fact]
    public async Task Wildcard_characters_in_a_name_match_only_themselves()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        await CreatedTopicAsync(admin, "100% C_");

        Assert.Equal(HttpStatusCode.Created, (await CreateTopicAsync(admin, "100x CX")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await CreateTopicAsync(admin, "100%")).StatusCode);
        await AssertRejectedAsync(await CreateTopicAsync(admin, "100% c_"), HttpStatusCode.Conflict, "duplicateName");
    }

    [Theory]
    [InlineData("", "emptyName")]
    [InlineData("   ", "emptyName")]
    [InlineData(null, "emptyName")]
    public async Task A_topic_needs_a_name(string? name, string code)
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var topic = await CreatedTopicAsync(admin, "Grafy");

        await AssertRejectedAsync(await CreateTopicAsync(admin, name!), HttpStatusCode.BadRequest, code);
        await AssertRejectedAsync(await RenameTopicAsync(admin, topic.Id, name!), HttpStatusCode.BadRequest, code);
    }

    [Fact]
    public async Task A_topic_name_longer_than_200_characters_is_rejected()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        Assert.Equal(HttpStatusCode.Created, (await CreateTopicAsync(admin, new string('a', 200))).StatusCode);
        var problem = await AssertRejectedAsync(await CreateTopicAsync(admin, new string('b', 201)), HttpStatusCode.BadRequest, "nameTooLong");
        Assert.Equal(200, problem.MaxNameLength);
    }

    [Fact]
    public async Task The_admin_deletes_a_topic()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var grafy = await CreatedTopicAsync(admin, "Grafy");
        var algebra = await CreatedTopicAsync(admin, "Algebra");

        var deleted = await admin.DeleteAsync(AdminTopicUri(grafy.Id), Ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal([algebra], await ListTopicsAsync(admin));
    }

    [Fact]
    public async Task Renaming_or_deleting_a_topic_that_does_not_exist_returns_404()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);

        Assert.Equal(HttpStatusCode.NotFound, (await RenameTopicAsync(admin, Guid.NewGuid(), "Grafy")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(AdminTopicUri(Guid.NewGuid()), Ct)).StatusCode);
    }

    [Fact]
    public async Task Visitors_cannot_create_rename_or_delete_topics()
    {
        await using var factory = new ApiFactory(postgres);
        using var admin = await LogInAsync(factory);
        var topic = await CreatedTopicAsync(admin, "Grafy");
        using var visitor = factory.CreateBrowserClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await CreateTopicAsync(visitor, "Algebra")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RenameTopicAsync(visitor, topic.Id, "Algebra")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.DeleteAsync(AdminTopicUri(topic.Id), Ct)).StatusCode);

        Assert.Equal([topic], await ListTopicsAsync(visitor));
    }
}
