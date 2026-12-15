using CommunicationClient.Pages;
using CommunicationClient.Services;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Api;

namespace CommunicationClient.ViewModels;

public partial class ProviderViewModel(ICommunicationApi api, INavigationService navigation, IDialogService dialogs) : ObservableObject, IQueryAttributable
{
    private const string SlackCallbackUrl = "com.companyname.communicationclient://slack";

    private Target? _target;
    private bool _loaded;

    [ObservableProperty]
    public partial string? Title { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleEnabledCommand))]
    public partial bool Configured { get; set; }

    [ObservableProperty]
    public partial bool Enabled { get; set; }

    [ObservableProperty]
    public partial bool ShowsTelegram { get; set; }

    [ObservableProperty]
    public partial bool ShowsSlack { get; set; }

    [ObservableProperty]
    public partial string? Account { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoginText), nameof(ShowsLogin), nameof(ShowsLogout))]
    public partial TelegramLoginStep? TelegramStep { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSlackConnect), nameof(ShowsSlackDisconnect))]
    public partial bool? SlackConnected { get; set; }

    [ObservableProperty]
    public partial string? ChatsStatus { get; set; }

    [ObservableProperty]
    public partial List<ChatGroup>? ChatGroups { get; set; }

    public string LoginText => TelegramStep is TelegramLoginStep.Code or TelegramLoginStep.Password ? "Continue login" : "Log in";

    public bool ShowsLogin => TelegramStep is not null and not TelegramLoginStep.LoggedIn;

    public bool ShowsLogout => TelegramStep == TelegramLoginStep.LoggedIn;

    public bool ShowsSlackConnect => SlackConnected == false;

    public bool ShowsSlackDisconnect => SlackConnected == true;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("target", out var value) && Enum.TryParse<Target>(value?.ToString(), out var target))
        {
            _target = target;
            Title = target.ToString();
        }
    }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [RelayCommand]
    private void Refresh() => IsRefreshing = true;

    [RelayCommand]
    private async Task Load()
    {
        try
        {
            if (_target is not { } target)
                return;

            if (!_loaded)
                Status = "Loading...";
            var response = await api.GetProviders();
            if (!response.IsSuccessfulWithContent)
            {
                if (_loaded)
                    await Toast.Make(response.ErrorMessage).Show();
                else
                    Status = response.ErrorMessage;
                return;
            }

            var provider = response.Content.FirstOrDefault(x => x.Target == target);
            if (provider == null)
            {
                Status = $"{target} does not receive messages";
                return;
            }

            _loaded = true;
            Configured = provider.Configured;
            Enabled = provider.Enabled;
            Status = Configured ? null : $"{target} is not set up on the server";

            if (!Configured)
            {
                ClearChats();
                return;
            }

            if (target == Target.Telegram)
                await LoadTelegram();
            else if (target == Target.Slack)
                await LoadSlack();
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    [RelayCommand(CanExecute = nameof(Configured))]
    private async Task ToggleEnabled()
    {
        if (_target is not { } target)
            return;

        var enabled = Enabled = !Enabled;
        var response = await api.SetProvider(target, new ProviderSwitch(enabled));
        if (response.IsSuccessful)
            return;

        Enabled = !enabled;
        await Toast.Make(response.ErrorMessage).Show();
    }

    [RelayCommand]
    private Task Login() => navigation.GoTo(nameof(TelegramLoginPage));

    [RelayCommand]
    private async Task Logout()
    {
        if (!await dialogs.Confirm("Telegram", "Log out of Telegram on the server?", "Log out", "Cancel"))
            return;

        var response = await api.TelegramLogout();
        if (!response.IsSuccessful)
        {
            await Toast.Make(response.ErrorMessage).Show();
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
            await Toast.Make(login.ErrorMessage).Show();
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
            if (error != "access_denied")
                await Toast.Make($"Slack sign-in failed: {error}").Show();
            return;
        }

        if (!result.Properties.TryGetValue("code", out var code) || !result.Properties.TryGetValue("state", out var state))
        {
            await Toast.Make("Slack did not return a sign-in code").Show();
            return;
        }

        var response = await api.CompleteSlackLogin(new SlackLoginCode(code, state));
        if (!response.IsSuccessful)
        {
            await Toast.Make(response.ErrorMessage).Show();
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
            await Toast.Make(response.ErrorMessage).Show();
            return;
        }

        await LoadSlack();
    }

    private async Task LoadTelegram()
    {
        ShowsTelegram = true;
        Account ??= "Loading...";
        var response = await api.GetTelegramLogin();
        if (!response.IsSuccessfulWithContent)
        {
            if (TelegramStep is null)
                Account = response.ErrorMessage;
            else
                await Toast.Make(response.ErrorMessage).Show();
            return;
        }

        var status = response.Content;
        Account = status.Step switch
        {
            TelegramLoginStep.LoggedIn => $"Connected as {status.Account}",
            TelegramLoginStep.Code or TelegramLoginStep.Password => "Login is not finished",
            _ => "Not connected"
        };
        TelegramStep = status.Step;

        if (TelegramStep == TelegramLoginStep.LoggedIn)
            await LoadChats(Target.Telegram);
        else
            ClearChats();
    }

    private async Task LoadSlack()
    {
        ShowsSlack = true;
        Account ??= "Loading...";
        var response = await api.GetSlackLogin();
        if (!response.IsSuccessfulWithContent)
        {
            if (SlackConnected is null)
                Account = response.ErrorMessage;
            else
                await Toast.Make(response.ErrorMessage).Show();
            return;
        }

        SlackConnected = response.Content.LoggedIn;
        Account = SlackConnected == true ? "Connected" : "Not connected";

        if (SlackConnected == true)
            await LoadChats(Target.Slack);
        else
            ClearChats();
    }

    private void ClearChats()
    {
        ChatGroups = null;
        ChatsStatus = null;
    }

    private async Task LoadChats(Target target)
    {
        var response = await api.GetChats(target);
        if (!response.IsSuccessfulWithContent)
        {
            if (ChatGroups is null)
                ChatsStatus = response.ErrorMessage;
            else
                await Toast.Make(response.ErrorMessage).Show();
            return;
        }

        var chats = response.Content;
        ChatGroups = new[]
            {
                new ChatGroup("Private chats", target, chats.Where(x => x.Kind == ChatKind.Private), ToggleChat),
                new ChatGroup("Groups", target, chats.Where(x => x.Kind == ChatKind.Group), ToggleChat),
                new ChatGroup("Channels", target, chats.Where(x => x.Kind == ChatKind.Channel), ToggleChat)
            }
            .Where(x => x.Count > 0)
            .ToList();
        ChatsStatus = null;
    }

    private async Task ToggleChat(ChatRow row)
    {
        if (!Enabled)
            return;

        var enabled = row.Enabled = !row.Enabled;
        var response = await api.SetChat(row.Target, row.ChatId, new ProviderSwitch(enabled));
        if (response.IsSuccessful)
            return;

        row.Enabled = !enabled;
        await Toast.Make(response.ErrorMessage).Show();
    }
}

public class ChatGroup : List<ChatRow>
{
    public ChatGroup(string title, Target target, IEnumerable<ChatStatus> chats, Func<ChatRow, Task> toggle)
    {
        Title = title;
        var list = chats.ToList();
        AddRange(list.Select((x, i) => new ChatRow(x, target, RowCorners.For(i, list.Count), toggle)));
    }

    public string Title { get; }
}

public partial class ChatRow(ChatStatus status, Target target, CornerRadius corners, Func<ChatRow, Task> toggle) : ObservableObject
{
    public Target Target { get; } = target;
    public string ChatId { get; } = status.ChatId;
    public string Title { get; } = status.Title;
    public CornerRadius Corners { get; } = corners;

    [ObservableProperty]
    public partial bool Enabled { get; set; } = status.Enabled;

    [RelayCommand]
    private Task Toggle() => toggle(this);
}
