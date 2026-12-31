using Microsoft.Extensions.Logging;
using SyncMobile.Services;
using SyncMobile.ViewModels;
#if ANDROID
using ZXing.Net.Maui.Controls;
#endif

namespace SyncMobile;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
#if ANDROID
			.UseBarcodeReader()
#endif
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
				fonts.AddFont("Inter-Regular.ttf", "InterRegular");
				fonts.AddFont("Inter-Medium.ttf", "InterMedium");
				fonts.AddFont("Inter-SemiBold.ttf", "InterSemiBold");
				fonts.AddFont("Inter-Bold.ttf", "InterBold");
			});

		// Dịch vụ dùng chung (bọc SyncMobile.Core).
		builder.Services.AddSingleton<DeviceIdentity>();
#if ANDROID
		builder.Services.AddSingleton<SyncService>();
		builder.Services.AddSingleton<HomeViewModel>();
		builder.Services.AddTransient<MainPage>();
#else
		builder.Services.AddSingleton<PcSyncService>();
		builder.Services.AddSingleton<DashboardViewModel>();
		builder.Services.AddTransient<DesktopPage>();
#endif

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
