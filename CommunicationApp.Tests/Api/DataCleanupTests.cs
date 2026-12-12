using CommunicationApi.Database;
using CommunicationApi.Services.Cleanup;
using CommunicationApp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommunicationApp.Tests.Api;

public sealed class DataCleanupTests(PostgresFixture postgres) : ApiTest(postgres)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DeletesOnlyRowsOlderThanRetention()
    {
        var now = DateTime.UtcNow;
        var newOutgoing = Guid.NewGuid();
        await InDb(db =>
        {
            db.IncomingMessages.AddRange(
                new IncomingMessage { Id = "old", ReceivedAt = now.AddDays(-8) },
                new IncomingMessage { Id = "new", ReceivedAt = now.AddDays(-6) });
            db.OutgoingMessages.AddRange(
                new OutgoingMessage { CreatedAt = now.AddDays(-31) },
                new OutgoingMessage { Id = newOutgoing, CreatedAt = now.AddDays(-29) });
            db.LoginCodes.AddRange(
                new LoginCode { PhoneNumber = ApiFactory.ClientPhoneNumber, CodeHash = "old", CreatedAt = now.AddHours(-25) },
                new LoginCode { PhoneNumber = ApiFactory.ClientPhoneNumber, CodeHash = "new", CreatedAt = now.AddHours(-23) });
            return db.SaveChangesAsync(Token);
        });

        using (var scope = Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<DataCleanup>().Run(Token);

        Assert.Equal("new", (await InDb(db => db.IncomingMessages.SingleAsync(Token))).Id);
        Assert.Equal(newOutgoing, (await InDb(db => db.OutgoingMessages.SingleAsync(Token))).Id);
        Assert.Equal("new", (await InDb(db => db.LoginCodes.SingleAsync(Token))).CodeHash);
    }

    private async Task<T> InDb<T>(Func<CommunicationApiDbContext, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<CommunicationApiDbContext>());
    }
}
