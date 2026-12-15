using CommunicationClient.Pages;
using CommunicationClient.Services;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Api;

namespace CommunicationClient.ViewModels;

public partial class ProvidersViewModel(ICommunicationApi api, INavigationService navigation, IDialogService dialogs, AuthSession session) : ObservableObject
{
    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    public partial List<ProviderRow> Providers { get; set; } = [];

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [RelayCommand]
    private void Refresh() => IsRefreshing = true;

    [RelayCommand]
    private async Task Load()
    {
        try
        {
            if (!await session.IsLoggedIn())
            {
                await navigation.GoTo(nameof(LoginPage));
                return;
            }

            if (Providers.Count == 0)
                Status = "Loading...";
            var response = await api.GetProviders();
            if (!response.IsSuccessfulWithContent)
            {
                if (Providers.Count == 0)
                    Status = response.ErrorMessage;
                else
                    await Toast.Make(response.ErrorMessage).Show();
                return;
            }

            var providers = response.Content;
            Providers = providers.Select((x, i) => new ProviderRow(x, RowCorners.For(i, providers.Count), Open)).ToList();
            Status = null;
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    [RelayCommand]
    private async Task SignOut()
    {
        if (await dialogs.Confirm("Sign out", "Sign out of this app?", "Sign out", "Cancel"))
            await session.LogOut();
    }

    private Task Open(ProviderRow row) => navigation.GoTo($"{nameof(ProviderPage)}?target={row.Target}");
}

public partial class ProviderRow(ProviderStatus status, CornerRadius corners, Func<ProviderRow, Task> open)
{
    public Target Target { get; } = status.Target;
    public CornerRadius Corners { get; } = corners;
    public string Title { get; } = status.Target.ToString();
    public string Subtitle { get; } = !status.Configured ? "Not set up" : status.Enabled ? "On" : "Off";
    public bool Configured { get; } = status.Configured;

    [RelayCommand(CanExecute = nameof(Configured))]
    private Task Open() => open(this);
}
