namespace SyncMobile.Phone;

public partial class ChooseFolderPage : ContentPage
{
    public ChooseFolderPage(ChooseFolderViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    private async void OnBack(object? sender, EventArgs e) => await Navigation.PopAsync();
}
