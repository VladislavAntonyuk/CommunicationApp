using CommunicationApi.Database;
using CommunicationApi.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Shared.Api;
using SlackNet;
using SlackNet.WebApi;

namespace CommunicationApi.Services.Slack;

public class SlackService(CommunicationApiDbContext dbContext, ICurrentUser currentUser, ISlackApiClient client) : ISlackService
{
    private const int PageSize = 200;

    private static readonly ConversationType[] ChatTypes =
        [ConversationType.PublicChannel, ConversationType.PrivateChannel, ConversationType.Mpim, ConversationType.Im];

    public async Task Send(string recipient, string text)
    {
        var login = await Login();
        await client.WithAccessToken(login.AccessToken).Chat.PostMessage(new SlackNet.WebApi.Message
        {
            Channel = recipient,
            Text = Escape(text)
        });
    }

    public async Task<List<ProviderChat>> GetChats()
    {
        var login = await Login();
        var api = client.WithAccessToken(login.AccessToken);

        var conversations = new List<Conversation>();
        string? cursor = null;
        do
        {
            var page = await api.Users.Conversations(excludeArchived: true, limit: PageSize, types: ChatTypes, cursor: cursor);
            conversations.AddRange(page.Channels);
            cursor = page.ResponseMetadata.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));

        var people = conversations.Any(x => x.IsIm) ? await People(api) : [];

        var chats = new List<ProviderChat>();
        foreach (var conversation in conversations)
        {
            if (!conversation.IsIm)
                chats.Add(new ProviderChat(conversation.Id, conversation.IsMpim ? conversation.Name ?? conversation.Id : $"#{conversation.Name}", ChatKind.Group));
            else if (conversation.User != null && conversation.User != login.SlackUserId && people.TryGetValue(conversation.User, out var name))
                chats.Add(new ProviderChat(conversation.Id, name, ChatKind.Private));
        }

        return chats;
    }

    private static async Task<Dictionary<string, string>> People(ISlackApiClient api)
    {
        var people = new Dictionary<string, string>();
        string? cursor = null;
        do
        {
            var page = await api.Users.List(cursor: cursor, limit: PageSize);
            foreach (var user in page.Members.Where(x => !x.Deleted))
                people[user.Id] = FirstSet(user.Profile?.DisplayName, user.Profile?.RealName, user.RealName, user.Name) ?? user.Id;
            cursor = page.ResponseMetadata.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));

        return people;
    }

    private async Task<SlackLogin> Login() =>
        await dbContext.SlackLogins.FirstOrDefaultAsync(x => x.UserId == currentUser.RequiredId)
        ?? throw new SlackLoginException("Slack is not connected");

    private static string? FirstSet(params string?[] values) => values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
