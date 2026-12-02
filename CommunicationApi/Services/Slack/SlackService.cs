using CommunicationApi.Database;
using CommunicationApi.Services.Auth;
using Microsoft.EntityFrameworkCore;
using SlackNet;
using SlackNet.WebApi;

namespace CommunicationApi.Services.Slack;

public class SlackService(CommunicationApiDbContext dbContext, ICurrentUser currentUser, ISlackApiClient client) : ISlackService
{
    public async Task Send(string recipient, string text)
    {
        var token = await dbContext.SlackLogins
            .Where(x => x.UserId == currentUser.RequiredId)
            .Select(x => x.AccessToken)
            .FirstOrDefaultAsync()
            ?? throw new SlackLoginException("Slack is not connected");

        await client.WithAccessToken(token).Chat.PostMessage(new Message
        {
            Channel = recipient,
            Text = Escape(text)
        });
    }

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
