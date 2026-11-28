using Statnice.Application.Admin;

namespace Statnice.Application.Tests.Admin;

public sealed class EnsureAdminAccountTests
{
    private static readonly AdminCredentials Configured = new("admin", "correct horse battery");

    [Fact]
    public async Task Creates_the_admin_account_from_the_configured_credentials_when_it_does_not_exist()
    {
        var store = new InMemoryAdminAccountStore();
        var handler = new EnsureAdminAccountHandler(store);

        await handler.HandleAsync(Configured, TestContext.Current.CancellationToken);

        Assert.Equal([Configured], store.Accounts);
    }

    [Fact]
    public async Task Does_not_create_a_second_account_when_the_admin_already_exists()
    {
        var store = new InMemoryAdminAccountStore();
        var handler = new EnsureAdminAccountHandler(store);

        await handler.HandleAsync(Configured, TestContext.Current.CancellationToken);
        await handler.HandleAsync(Configured, TestContext.Current.CancellationToken);

        Assert.Single(store.Accounts);
    }

    private sealed class InMemoryAdminAccountStore : IAdminAccountStore
    {
        public List<AdminCredentials> Accounts { get; } = [];

        public Task<bool> ExistsAsync(string userName, CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.Exists(a => a.UserName == userName));

        public Task CreateAsync(AdminCredentials credentials, CancellationToken cancellationToken)
        {
            Accounts.Add(credentials);
            return Task.CompletedTask;
        }
    }
}
