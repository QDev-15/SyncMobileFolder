using SyncMobile.ViewModels;

namespace SyncMobile;

public partial class DesktopPage : ContentPage
{
	private readonly DashboardViewModel _viewModel;

	public DesktopPage(DashboardViewModel viewModel)
	{
		InitializeComponent();
		BindingContext = _viewModel = viewModel;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		await _viewModel.StartAsync();
	}
}
