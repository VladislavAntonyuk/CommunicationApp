using AndroidX.AppCompat.App;
using AndroidX.Core.View;
using CommunicationClient.Services;
using DialogFragment = AndroidX.Fragment.App.DialogFragment;

namespace CommunicationClient;

public partial class App : Application
{
    private readonly AuthSession _session;

    public App(AuthSession session)
    {
        InitializeComponent();
        _session = session;
        RequestedThemeChanged += (_, e) => UpdateModalStatusBars(e.RequestedTheme);
    }

    private static void UpdateModalStatusBars(AppTheme theme)
    {
        if (Platform.CurrentActivity is not AppCompatActivity activity)
            return;

        foreach (var modal in activity.SupportFragmentManager.Fragments.OfType<DialogFragment>())
        {
            if (modal.Dialog?.Window is { DecorView: { } decorView } window && WindowCompat.GetInsetsController(window, decorView) is { } controller)
                controller.AppearanceLightStatusBars = theme != AppTheme.Dark;
        }
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new AppShell(_session));
    }
}
