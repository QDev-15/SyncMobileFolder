using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Net.Wifi;
using Android.OS;

namespace SyncMobile;

/// <summary>Giữ kết nối khi tắt màn hình hoặc chuyển sang app khác (Android bắt buộc có thông báo).</summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeConnectedDevice)]
public sealed class SyncForegroundService : Service
{
    private const string Channel = "sync";
    private WifiManager.WifiLock? _wifi;
    private PowerManager.WakeLock? _cpu;

    public static void Start(string pcName)
    {
        var context = Android.App.Application.Context;
        var intent = new Intent(context, typeof(SyncForegroundService)).PutExtra("pc", pcName);
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) context.StartForegroundService(intent);
        else context.StartService(intent);
    }

    public static void Stop() => Android.App.Application.Context.StopService(new Intent(Android.App.Application.Context, typeof(SyncForegroundService)));

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        Notification.Builder builder;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            var manager = (NotificationManager)GetSystemService(NotificationService)!;
            manager.CreateNotificationChannel(new NotificationChannel(Channel, "Đồng bộ", NotificationImportance.Low));
            builder = new Notification.Builder(this, Channel);
        }
        else builder = new Notification.Builder(this);

        var open = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)), PendingIntentFlags.Immutable);
        var notification = builder.SetContentTitle("SyncMobile đang bật")!
            .SetContentText($"Giữ kết nối với {intent?.GetStringExtra("pc")}")!
            .SetSmallIcon(Android.Resource.Drawable.StatNotifySync)!
            .SetContentIntent(open)!.SetOngoing(true)!.Build();
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) StartForeground(1, notification, ForegroundService.TypeConnectedDevice);
        else StartForeground(1, notification);

        if (_cpu is null)
        {
            _cpu = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial, "SyncMobile:sync");
            _cpu!.Acquire();
            _wifi = ((WifiManager)GetSystemService(WifiService)!).CreateWifiLock(Android.Net.WifiMode.FullHighPerf, "SyncMobile:sync");
            _wifi!.Acquire();
        }
        return StartCommandResult.NotSticky;
    }

    public override void OnDestroy()
    {
        _cpu?.Release();
        _wifi?.Release();
        base.OnDestroy();
    }
}
