using CommunicationClient.Pages;
using CommunicationClient.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Api;

namespace CommunicationClient.ViewModels;

public partial class ProvidersViewModel(ICommunicationApi api, INavigationService navigation, IDialogService dialogs, AuthSession session) : ObservableObject
{
    private const string SlackCallbackUrl = "com.companyname.communicationclient://slack";

    private readonly Dictionary<Target, List<ChatGroup>> _chats = [];

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    public partial List<ProviderRow> Providers { get; set; } = [];

    [ObservableProperty]
    public partial bool ShowsTelegram { get; set; }

    [ObservableProperty]
    public partial string? TelegramAccount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoginText), nameof(ShowsLogin), nameof(ShowsLogout))]
    public partial TelegramLoginStep? TelegramStep { get; set; }

    [ObservableProperty]
    public partial bool ShowsSlack { get; set; }

    [ObservableProperty]
    public partial string? SlackAccount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSlackConnect), nameof(ShowsSlackDisconnect))]
    public partial bool? SlackConnected { get; set; }

    [ObservableProperty]
    public partial bool ShowsChats { get; set; }

    [ObservableProperty]
    public partial string? ChatsStatus { get; set; }

    [ObservableProperty]
    public partial List<ChatGroup>? ChatGroups { get; set; }

    public string LoginText => TelegramStep is TelegramLoginStep.Code or TelegramLoginStep.Password ? "Continue login" : "Log in";

    public bool ShowsLogin => TelegramStep is not null and not TelegramLoginStep.LoggedIn;

    public bool ShowsLogout => TelegramStep == TelegramLoginStep.LoggedIn;

    public bool ShowsSlackConnect => SlackConnected == false;

    public bool ShowsSlackDisconnect => SlackConnected == true;

    [RelayCommand]
    private async Task Load()
    {
        if (!await session.IsLoggedIn())
        {
            await navigation.GoTo(nameof(LoginPage));
            return;
        }

        Status = "Loading...";
        var response = await api.GetProviders();
        if (!response.IsSuccessfulWithContent)
        {
            Status = response.ErrorMessage;
            return;
        }

        var providers = response.Content;
        Providers = providers.Select(x => new ProviderRow(x, ToggleProvider)).ToList();
        Status = null;
        ChatsStatus = null;

        if (providers.Any(x => x is { Target: Target.Telegram, Configured: true }))
            await LoadTelegram();

        if (providers.Any(x => x is { Target: Target.Slack, Configured: true }))
            await LoadSlack();
    }

    [RelayCommand]
    private Task Login() => navigation.GoTo(nameof(TelegramLoginPage));

    [RelayCommand]
    private async Task SignOut()
    {
        if (await dialogs.Confirm("Sign out", "Sign out of this app?", "Sign out", "Cancel"))
            await session.LogOut();
    }

    [RelayCommand]
    private async Task Logout()
    {
        if (!await dialogs.Confirm("Telegram", "Log out of Telegram on the server?", "Log out", "Cancel"))
            return;

        var response = await api.TelegramLogout();
        if (!response.IsSuccessful)
        {
            TelegramAccount = response.ErrorMessage;
            return;
        }

        await LoadTelegram();
    }

    [RelayCommand]
    private async Task ConnectSlack()
    {
        var login = await api.GetSlackLogin();
        if (!login.IsSuccessfulWithContent)
        {
            SlackAccount = login.ErrorMessage;
            return;
        }

        if (login.Content.SignInUrl is not { } signInUrl)
        {
            await LoadSlack();
            return;
        }

        WebAuthenticatorResult result;
        try
        {
            result = await WebAuthenticator.Default.AuthenticateAsync(new Uri(signInUrl), new Uri(SlackCallbackUrl));
        }
        catch (TaskCanceledException)
        {
            return;
        }

        if (result.Properties.TryGetValue("error", out var error))
        {
            SlackAccount = error == "access_denied" ? "Slack sign-in was cancelled" : $"Slack sign-in failed: {error}";
            return;
        }

        if (!result.Properties.TryGetValue("code", out var code) || !result.Properties.TryGetValue("state", out var state))
        {
            SlackAccount = "Slack did not return a sign-in code";
            return;
        }

        var response = await api.CompleteSlackLogin(new SlackLoginCode(code, state));
        if (!response.IsSuccessful)
        {
            SlackAccount = response.ErrorMessage;
            return;
        }

        await LoadSlack();
    }

    [RelayCommand]
    private async Task DisconnectSlack()
    {
        if (!await dialogs.Confirm("Slack", "Disconnect Slack on the server?", "Disconnect", "Cancel"))
            return;

        var response = await api.SlackLogout();
        if (!response.IsSuccessful)
        {
            SlackAccount = response.ErrorMessage;
            return;
        }

        await LoadSlack();
    }

    private async Task LoadTelegram()
    {
        ShowsTelegram = true;
        TelegramStep = null;
        SetChats(Target.Telegram, null);
        TelegramAccount = "Loading...";
        var response = await api.GetTelegramLogin();
        if (!response.IsSuccessfulWithContent)
        {
            TelegramAccount = response.ErrorMessage;
            return;
        }

        var status = response.Content;
        TelegramAccount = status.Step switch
        {
            TelegramLoginStep.LoggedIn => $"Connected as {status.Account}",
            TelegramLoginStep.Code or TelegramLoginStep.Password => "Login is not finished",
            _ => "Not connected"
        };
        TelegramStep = status.Step;

        if (TelegramStep == TelegramLoginStep.LoggedIn)
            await LoadChats(Target.Telegram);
    }

    private async Task LoadSlack()
    {
        ShowsSlack = true;
        SlackConnected = null;
        SetChats(Target.Slack, null);
        SlackAccount = "Loading...";
        var response = await api.GetSlackLogin();
        if (!response.IsSuccessfulWithContent)
        {
            SlackAccount = response.ErrorMessage;
            return;
        }

        SlackConnected = response.Content.LoggedIn;
        SlackAccount = SlackConnected == true ? "Connected" : "Not connected";

        if (SlackConnected == true)
            await LoadChats(Target.Slack);
    }

    private async Task LoadChats(Target target)
    {
        var response = await api.GetChats(target);
        if (!response.IsSuccessfulWithContent)
        {
            ChatsStatus = $"{target} chats: {response.ErrorMessage}";
            return;
        }

        var chats = response.Content;
        SetChats(target, new[]
            {
                new ChatGroup($"{target} · Private chats", target, chats.Where(x => x.Kind == ChatKind.Private), ToggleChat),
                new ChatGroup($"{target} · Groups", target, chats.Where(x => x.Kind == ChatKind.Group), ToggleChat),
                new ChatGroup($"{target} · Channels", target, chats.Where(x => x.Kind == ChatKind.Channel), ToggleChat)
            }
            .Where(x => x.Count > 0)
            .ToList());
    }

    private void SetChats(Target target, List<ChatGroup>? groups)
    {
        if (groups == null)
            _chats.Remove(target);
        else
            _chats[target] = groups;

        ChatGroups = _chats.OrderBy(x => x.Key).SelectMany(x => x.Value).ToList();
        ShowsChats = ChatGroups.Count > 0;
    }

    private async Task ToggleProvider(ProviderRow row)
    {
        var enabled = row.Enabled = !row.Enabled;
        var response = await api.SetProvider(row.Target, new ProviderSwitch(enabled));
        if (response.IsSuccessful)
        {
            Status = null;
            return;
        }

        row.Enabled = !enabled;
        Status = response.ErrorMessage;
    }

    private async Task ToggleChat(ChatRow row)
    {
        var enabled = row.Enabled = !row.Enabled;
        var response = await api.SetChat(row.Target, row.ChatId, new ProviderSwitch(enabled));
        if (response.IsSuccessful)
        {
            ChatsStatus = null;
            return;
        }

        row.Enabled = !enabled;
        ChatsStatus = response.ErrorMessage;
    }
}

public partial class ProviderRow(ProviderStatus status, Func<ProviderRow, Task> toggle) : ObservableObject
{
    public Target Target { get; } = status.Target;
    public string Title { get; } = status.Configured ? status.Target.ToString() : $"{status.Target} (not set up)";
    public bool Configured { get; } = status.Configured;

    [ObservableProperty]
    public partial bool Enabled { get; set; } = status.Enabled;

    [RelayCommand(CanExecute = nameof(Configured))]
    private Task Toggle() => toggle(this);
}

public class ChatGroup(string title, Target target, IEnumerable<ChatStatus> chats, Func<ChatRow, Task> toggle)
    : List<ChatRow>(chats.Select(x => new ChatRow(x, target, toggle)))
{
    public string Title { get; } = title;
}

public partial class ChatRow(ChatStatus status, Target target, Func<ChatRow, Task> toggle) : ObservableObject
{
    public Target Target { get; } = target;
    public string ChatId { get; } = status.ChatId;
    public string Title { get; } = status.Title;

    [ObservableProperty]
    public partial bool Enabled { get; set; } = status.Enabled;

    [RelayCommand]
    private Task Toggle() => toggle(this);
}
