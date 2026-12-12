using CommunicationApi.Database;
using CommunicationApi.Endpoints;
using CommunicationApi.Services;
using CommunicationApi.Services.Auth;
using CommunicationApi.Services.Cleanup;
using CommunicationApi.Services.Email;
using CommunicationApi.Services.Messaging;
using CommunicationApi.Services.Slack;
using CommunicationApi.Services.Teams;
using CommunicationApi.Services.Telegram;
using Mailjet.Client;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shared.Api;
using SlackNet.AspNetCore;
using Silverback.Configuration;
using Silverback.Messaging.Configuration;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.Configure<HostOptions>(opts =>
{
    opts.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;
});

builder.Services.Configure<SlackSettings>(builder.Configuration.GetSection("Slack"));
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
builder.Services.Configure<MqttSettings>(builder.Configuration.GetSection("Mqtt"));
builder.Services.Configure<AuthSettings>(builder.Configuration.GetSection("Auth"));
builder.Services.Configure<RetentionSettings>(builder.Configuration.GetSection("Retention"));
builder.Services.AddScoped<LoginCodeService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
builder.Services.AddAuthorization();
builder.Services.AddDbContext<CommunicationApiDbContext>(s => s.UseNpgsql(builder.Configuration.GetConnectionString("CommunicationApiDb")));
builder.Services.AddSilverback()
    .WithConnectionToMessageBroker(options => options.AddMqtt().ConnectAfterStartup().RetryOnConnectionFailure())
    .AddBrokerClientsConfigurator<BrokerClientsConfigurator>()
    .AddScopedSubscriber<SmsAckSubscriber>()
    .AddScopedSubscriber<IncomingSmsSubscriber>()
    .AddScopedErrorPolicyCallback<IncomingSmsSkipRecorder>();
builder.Services.AddHttpClient<IMailjetClient, MailjetClient>((services, client) =>
{
    var settings = services.GetRequiredService<IOptions<EmailSettings>>().Value;
    client.SetDefaultSettings();
    client.UseBasicAuthentication(settings.ApiKey, settings.ApiSecret);
});
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<ITelegramService, TelegramService>();
builder.Services.AddScoped<ISlackService, SlackService>();
builder.Services.AddScoped<ITeamsService, TeamsService>();
builder.Services.AddScoped<ISlackAuthClient, SlackAuthClient>();
builder.Services.AddScoped<SlackLoginService>();
builder.Services.AddSlackNet(slack =>
{
    slack.RegisterEventHandler<SlackMessageHandler>();

    var settings = builder.Configuration.GetSection("Slack").Get<SlackSettings>();
    if (settings == null || !ReceivingProviders.IsConfigured(Target.Slack, builder.Configuration))
        return;

    if (settings.UseSocketMode)
        slack.UseAppLevelToken(settings.AppLevelToken!).UseSocketMode(true);
    else
        slack.UseSigningSecret(settings.SigningSecret!);
});
builder.Services.AddScoped<IncomingSmsRouter>();
builder.Services.AddHostedService<TelegramBackgroundService>();
builder.Services.AddScoped<OutgoingSmsSender>();
builder.Services.AddScoped<DataCleanup>();
builder.Services.AddHostedService<DataCleanupService>();
builder.Services.AddSingleton<TelegramLogins>();
builder.Services.AddScoped<ITelegramLogin>(sp => sp.GetRequiredService<TelegramLogins>().For(sp.GetRequiredService<ICurrentUser>().RequiredId));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseSlackNet();

app.MapGet("/", () => {
    return "Created by DotNetChickUa. See demo video describing how to use the API: https://github.com/DotNetChickUa/CommunicationApp/blob/main/demo.mp4";
});

app.MapAuth();
app.MapSlackCallback();

var protectedApi = app.MapGroup("").RequireAuthorization();
protectedApi.MapProviders();
protectedApi.MapTelegramLogin();
protectedApi.MapSlackLogin();

using var scope = app.Services.CreateScope();
await using var dbContext = scope.ServiceProvider.GetRequiredService<CommunicationApiDbContext>();
await dbContext.Database.MigrateAsync();

app.Run();
