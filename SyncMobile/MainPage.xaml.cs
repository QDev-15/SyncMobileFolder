using SyncMobile.ViewModels;

namespace SyncMobile;

/// <summary>Trang chính trên điện thoại.</summary>
public partial class MainPage : ContentPage
{
	private readonly HomeViewModel _viewModel;
	private bool _started;

	public MainPage(HomeViewModel viewModel)
	{
		InitializeComponent();
		BindingContext = _viewModel = viewModel;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (_started) return;
		_started = true;
		_viewModel.Sync.StartIfWanted();
	}
}
