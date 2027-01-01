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
    private static SyncForegroundService? _current;
    private static long _shownAt;
    private static string _shown = "";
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

    /// <summary>Đổi nội dung thông báo. Android chặn thông báo cập nhật quá dày nên con số chỉ đổi khoảng một lần mỗi giây.</summary>
    public static void Update(string title, string text, int done = 0, int total = 0, bool indeterminate = false)
    {
        if (_current is not { } service) return;
        var kind = total > 0 ? "tiến độ" : title;
        if (kind == _shown && (total == 0 || SystemClock.ElapsedRealtime() - _shownAt < 1000)) return;
        (_shown, _shownAt) = (kind, SystemClock.ElapsedRealtime());
        ((NotificationManager)service.GetSystemService(NotificationService)!).Notify(1, service.Build(title, text, done, total, indeterminate));
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        _current = this;
        _shown = "";
        var notification = Build("Đang tìm máy tính…", intent?.GetStringExtra("pc") ?? "");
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

    private Notification Build(string title, string text, int done = 0, int total = 0, bool indeterminate = false)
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
        builder.SetContentTitle(title)!.SetContentText(text)!.SetOnlyAlertOnce(true);
        if (total > 0 || indeterminate) builder.SetProgress(total, done, indeterminate);
        return builder
            .SetSmallIcon(Android.Resource.Drawable.StatNotifySync)!
            .SetContentIntent(open)!.SetOngoing(true)!.Build()!;
    }

    public override void OnDestroy()
    {
        if (_current == this) _current = null;
        _cpu?.Release();
        _wifi?.Release();
        base.OnDestroy();
    }
}
