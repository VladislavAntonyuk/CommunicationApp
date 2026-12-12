using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;

namespace CommunicationClient.Services;

public interface ISnackbarService
{
    Task Show(string message);
}

public class ToolkitSnackbarService : ISnackbarService
{
    public Task Show(string message)
    {
        var dark = Application.Current!.RequestedTheme == AppTheme.Dark;
        var options = new SnackbarOptions
        {
            BackgroundColor = GetColor(dark ? "Gray200" : "Gray950"),
            TextColor = GetColor(dark ? "Gray950" : "White")
        };
        return Snackbar.Make(message, actionButtonText: string.Empty, visualOptions: options).Show();
    }

    private static Color GetColor(string key) => (Color)Application.Current!.Resources[key];
}
