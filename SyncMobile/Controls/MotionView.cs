using System.Diagnostics;

namespace SyncMobile.Controls;

public static class Motion
{
    /// <summary>App đang ẩn: ngừng vẽ để đỡ tốn pin.</summary>
    public static bool Paused { get; set; }

    /// <summary>Người dùng đã tắt hiệu ứng trong cài đặt hệ thống.</summary>
    public static bool Reduced =>
#if ANDROID
        Android.Provider.Settings.Global.GetFloat(Android.App.Application.Context.ContentResolver, Android.Provider.Settings.Global.AnimatorDurationScale, 1f) == 0f;
#elif WINDOWS
        !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
#else
        false;
#endif
}

/// <summary>Hình tự vẽ có chuyển động. Đồng hồ chỉ chạy khi hình đang hiện và trạng thái cần động.</summary>
public abstract class MotionView : GraphicsView, IDrawable
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    // Một nhịp chung cho mọi hình: cả màn chỉ vẽ lại một lần mỗi nhịp, thay vì mỗi hình một lần.
    private static readonly List<MotionView> Moving = [];
    private static IDispatcherTimer? _timer;
    private TimeSpan _since;

    protected MotionView()
    {
        Drawable = this;
        InputTransparent = true;
        BackgroundColor = Colors.Transparent;
        Loaded += (_, _) => Restart();
        Unloaded += (_, _) => Moving.Remove(this);
    }

    protected bool Still { get; private set; }

    /// <summary>Số giây từ lúc đổi trạng thái; khi tắt hiệu ứng thì coi như đã chạy xong từ lâu.</summary>
    protected float Elapsed => Still ? 1000 : (float)(Clock.Elapsed - _since).TotalSeconds;

    /// <summary>Trạng thái hiện tại động trong bao nhiêu giây: 0 = đứng yên, vô cực = chạy mãi.</summary>
    protected abstract double Duration { get; }

    public abstract void Draw(ICanvas canvas, RectF area);

    protected void Restart()
    {
        _since = Clock.Elapsed;
        Invalidate();
        if (!IsLoaded) return;
        Still = Motion.Reduced;
        Moving.Remove(this);
        if (Still || Duration <= 0) return;
        Moving.Add(this);
        if (_timer is null)
        {
            _timer = Application.Current!.Dispatcher.CreateTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(33);
            _timer.Tick += (_, _) => TickAll();
        }
        if (!_timer.IsRunning) _timer.Start();
    }

    private static void TickAll()
    {
        if (Moving.Count == 0) { _timer!.Stop(); return; }
        if (Motion.Paused) return;
        for (int i = Moving.Count - 1; i >= 0; i--) Moving[i].Tick();
    }

    private void Tick()
    {
        for (Element? e = this; e is not null; e = e.Parent)
            if (e is VisualElement { IsVisible: false }) return;
        Invalidate();
        if (Elapsed > Duration) Moving.Remove(this);
    }

    protected static BindableProperty Property<TView, T>(string name, T value, bool restart = true) where TView : MotionView
        => BindableProperty.Create(name, typeof(T), typeof(TView), value,
            propertyChanged: (v, _, _) => { if (restart) ((TView)v).Restart(); else ((TView)v).Invalidate(); });
}
