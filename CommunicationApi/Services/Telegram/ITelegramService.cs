using Shared.Api;

namespace CommunicationApi.Services.Telegram;

public interface ITelegramService
{
    Task Send(string recipient, string text);
    Task<List<ProviderChat>> GetChats();
}

