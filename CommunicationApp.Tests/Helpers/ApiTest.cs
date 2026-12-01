namespace CommunicationApp.Tests.Helpers;

public abstract class ApiTest(PostgresFixture postgres) : IAsyncDisposable
{
    protected ApiFactory Factory { get; } = new(postgres);

    protected HttpClient Client => field ??= Factory.CreateClient().Authorized(Factory.Services);

    protected HttpClient AnonymousClient => field ??= Factory.CreateClient();

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}
