using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace SyncMobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ScreenOrientation = ScreenOrientation.Portrait, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // Thanh trạng thái cùng màu nền trang, biểu tượng tối.
#pragma warning disable CA1422, CA1416
        Window!.SetStatusBarColor(Android.Graphics.Color.ParseColor("#f1f5f9"));
        Window.SetNavigationBarColor(Android.Graphics.Color.White);
        AndroidX.Core.View.WindowCompat.GetInsetsController(Window, Window.DecorView)!.AppearanceLightStatusBars = true;
#pragma warning restore CA1422, CA1416
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        Storage.FolderPicker.OnResult(requestCode, resultCode, data);
    }
}
