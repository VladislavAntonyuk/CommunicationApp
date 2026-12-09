using CommunicationClient.ViewModels;

namespace CommunicationClient.Pages;

public partial class ProviderPage : ContentPage
{
    public ProviderPage(ProviderViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
