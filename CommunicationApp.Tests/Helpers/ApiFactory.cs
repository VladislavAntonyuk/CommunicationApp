using CommunicationApi.Services;
using CommunicationApi.Services.Auth;
using CommunicationApi.Services.Email;
using CommunicationApi.Services.Slack;
using CommunicationApi.Services.Teams;
using CommunicationApi.Services.Telegram;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Shared.Api;
using Silverback.Messaging.Publishing;

namespace CommunicationApp.Tests.Helpers;

public class ApiFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    private readonly string _database = $"test_{Guid.NewGuid():N}";

    public const string ClientPhoneNumber = "+380501234567";
    public const string OtherPhoneNumber = "+380671234567";

    public FakeSenders Senders { get; } = new();

    public FakeTelegramLogin TelegramLogin { get; } = new();

    public FakeMessagePublisher Publisher { get; } = new();

    public FakeSlackAuthClient SlackAuth { get; } = new();

    public async Task SendSms(Message message, string phoneNumber = ClientPhoneNumber)
    {
        var user = TestTokens.SaveUser(Services, phoneNumber);
        await using var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentUser>().Set(user.Id);
        await scope.ServiceProvider.GetRequiredService<OutgoingSmsSender>().Send(Target.Telegram, message);
    }

    protected virtual void ConfigureMessaging(IServiceCollection services)
    {
        services.RemoveAll<IHostedService>();
        services.AddSingleton<IPublisher>(Publisher);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:AllowedRegions:0", "UA");
        builder.UseSetting("Auth:AllowedRegions:1", "US");
        builder.UseSetting("ConnectionStrings:CommunicationApiDb", postgres.ConnectionString(_database));
        builder.UseSetting("Slack:ClientId", "client-id");
        builder.UseSetting("Slack:ClientSecret", "client-secret");
        builder.UseSetting("Slack:RedirectUrl", "https://api.test/slack/oauth/callback");
        builder.UseSetting("Slack:SigningSecret", "signing-secret");

        builder.ConfigureTestServices(services =>
        {
            ConfigureMessaging(services);

            services.AddSingleton<IEmailService>(Senders);
            services.AddScoped(sp => Senders.ForUser(sp.GetRequiredService<ICurrentUser>()));
            services.AddSingleton<ITeamsService>(Senders);
            services.AddSingleton<ISlackService>(Senders);
            services.AddSingleton<ISlackAuthClient>(SlackAuth);
            services.AddSingleton<ITelegramLogin>(TelegramLogin);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await postgres.DropDatabase(_database);
    }
}
