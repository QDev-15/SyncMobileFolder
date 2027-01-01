using Microsoft.Extensions.DependencyInjection;

namespace SyncMobile;

public partial class App : Application
{
	private readonly IServiceProvider _services;

	public App(IServiceProvider services)
	{
		InitializeComponent();
		_services = services;
		UserAppTheme = AppTheme.Light; // mockup chỉ thiết kế cho nền sáng
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
#if WINDOWS
		var window = new Window(_services.GetRequiredService<DesktopPage>())
		{
			Title = "SyncMobile",
			Width = 1280,
			Height = 800,
			MinimumWidth = 960,
			MinimumHeight = 620,
			TitleBar = BuildTitleBar(),
		};
		// Đóng app: ngắt điện thoại đàng hoàng và ghi lại những thay đổi chưa kịp gửi.
		PauseMotionWhenHidden(window);
		window.Destroying += (_, _) => _services.GetRequiredService<Services.PcSyncService>().Dispose();
		return window;
#else
		var window = new Window(new NavigationPage(_services.GetRequiredService<MainPage>()));
		PauseMotionWhenHidden(window);
		return window;
#endif
	}

	private static void PauseMotionWhenHidden(Window window)
	{
		window.Stopped += (_, _) => Controls.Motion.Paused = true;
		window.Resumed += (_, _) => Controls.Motion.Paused = false;
		window.Activated += (_, _) => Controls.Motion.Paused = false;
	}

#if WINDOWS
	private static TitleBar BuildTitleBar()
	{
		var mark = new Image { Source = "logo_mark.png", WidthRequest = 24, HeightRequest = 24, VerticalOptions = LayoutOptions.Center };
		var name = new Label
		{
			Text = "SyncMobile",
			FontFamily = "InterBold",
			FontSize = 14,
			TextColor = Color.FromArgb("#0f172a"),
			VerticalOptions = LayoutOptions.Center,
		};
		return new TitleBar
		{
			HeightRequest = 46,
			BackgroundColor = Colors.White,
			LeadingContent = new HorizontalStackLayout { Spacing = 10, Padding = new Thickness(16, 0), Children = { mark, name } },
		};
	}
#endif
}