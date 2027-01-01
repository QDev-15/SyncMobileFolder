namespace SyncMobile.Controls;

/// <summary>Kiểu hình của một trạng thái; màu và chuyển động đi theo nó.</summary>
public enum LinkVisual { Off, Busy, Done, Waiting, Retry, Error }

/// <summary>Màu trạng thái trong thiết kế đã duyệt. Mỗi màu giữ đúng một nghĩa trên cả hai máy.</summary>
public static class StatusColors
{
    private static Color Pick(LinkVisual v, string off, string busy, string done, string warn, string error) => Color.FromArgb(v switch
    {
        LinkVisual.Busy => busy,
        LinkVisual.Done => done,
        LinkVisual.Waiting or LinkVisual.Retry => warn,
        LinkVisual.Error => error,
        _ => off,
    });

    public static Color Text(LinkVisual v) => Pick(v, "#475569", "#1d4ed8", "#166534", "#92400e", "#991b1b");
    public static Color Fill(LinkVisual v) => Pick(v, "#64748b", "#2563eb", "#16a34a", "#b45309", "#dc2626");
    public static Color Tint(LinkVisual v) => Pick(v, "#e2e8f0", "#dbeafe", "#dcfce7", "#fef3c7", "#fee2e2");
    public static Color Line(LinkVisual v) => Pick(v, "#e2e8f0", "#bfdbfe", "#bbf7d0", "#fcd34d", "#fecaca");
}

/// <summary>Nét vẽ icon trên khung 24×24.</summary>
public static class Glyphs
{
    public const string Up = "M12 19 L12 5 M6 11 L12 5 L18 11";
    public const string Down = "M12 5 L12 19 M6 13 L12 19 L18 13";
    public const string Check = "M5 12.5 L9.5 17 L19 7.5";
    public const string Pause = "M9 7 L9 17 M15 7 L15 17";
    public const string Alert = "M12 6.5 L12 13 M12 17.4 L12 17.5";
    public const string Wifi = "M4 10 Q12 3.4 20 10 M7.5 13.7 Q12 10 16.5 13.7 M12 17.4 L12 17.5";
    public const string Find = "M17 11 C17 14.3 14.3 17 11 17 C7.7 17 5 14.3 5 11 C5 7.7 7.7 5 11 5 C14.3 5 17 7.7 17 11 M15.5 15.5 L20 20";
    public const string Retry = "M19 12 C19 15.9 15.9 19 12 19 C8.1 19 5 15.9 5 12 C5 8.1 8.1 5 12 5 C14.6 5 16.8 6.3 18 8.4 M18.4 4 L18.4 8.6 L13.8 8.6";

    private static readonly Dictionary<string, PathF> Cache = [];

    public static void Draw(ICanvas canvas, string glyph, float cx, float cy, float size, Color color, float stroke)
    {
        if (glyph.Length == 0) return;
        if (!Cache.TryGetValue(glyph, out var path)) Cache[glyph] = path = PathBuilder.Build(glyph);
        canvas.SaveState();
        canvas.Translate(cx - size / 2, cy - size / 2);
        canvas.Scale(size / 24, size / 24);
        canvas.StrokeColor = color;
        canvas.StrokeSize = stroke;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeLineJoin = LineJoin.Round;
        canvas.DrawPath(path);
        canvas.RestoreState();
    }

    /// <summary>Cung tròn 90° xoay quanh tâm.</summary>
    public static void Arc(ICanvas canvas, float cx, float cy, float r, float seconds, Color color, float stroke)
    {
        canvas.SaveState();
        canvas.Rotate(seconds * 400 % 360, cx, cy);
        canvas.StrokeColor = color;
        canvas.StrokeSize = stroke;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.DrawArc(cx - r, cy - r, 2 * r, 2 * r, 90, 0, true, false);
        canvas.RestoreState();
    }
}

/// <summary>Huy hiệu tròn: vòng xoay khi đang chạy, dấu tích nảy khi xong, vòng cạn dần khi chờ thử lại.</summary>
public sealed class StatusBadge : MotionView
{
    public static readonly BindableProperty LookProperty = Property<StatusBadge, LinkVisual>(nameof(Look), LinkVisual.Off);
    public static readonly BindableProperty GlyphProperty = Property<StatusBadge, string>(nameof(Glyph), "", restart: false);

    public LinkVisual Look { get => (LinkVisual)GetValue(LookProperty); set => SetValue(LookProperty, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    /// <summary>Thời gian chờ của vòng đếm ngược.</summary>
    public double Countdown { get; set; } = 5;

    protected override double Duration => Look switch
    {
        LinkVisual.Busy => double.PositiveInfinity,
        LinkVisual.Retry => Countdown,
        LinkVisual.Done or LinkVisual.Error => 0.6,
        _ => 0,
    };

    public override void Draw(ICanvas canvas, RectF area)
    {
        float size = Math.Min(area.Width, area.Height), cx = area.Center.X, cy = area.Center.Y, r = size / 2 - 2, t = Elapsed;
        var main = StatusColors.Fill(Look);
        if (Look == LinkVisual.Error) cx += t < 0.45f ? MathF.Sin(t * 28) * 2 : 0;

        bool solid = Look is LinkVisual.Done or LinkVisual.Error;
        float scale = Look != LinkVisual.Done || t >= 0.45f ? 1 : t < 0.27f ? 0.5f + t / 0.27f * 0.6f : 1.1f - (t - 0.27f) / 0.18f * 0.1f;
        canvas.FillColor = solid ? main : Look switch
        {
            LinkVisual.Busy => Color.FromArgb("#eff6ff"),
            LinkVisual.Off => StatusColors.Tint(Look),
            _ => Color.FromArgb("#fffbeb"),
        };
        canvas.FillCircle(cx, cy, r * scale);

        if (Look is LinkVisual.Busy or LinkVisual.Waiting or LinkVisual.Retry)
        {
            canvas.StrokeColor = Look == LinkVisual.Busy ? StatusColors.Tint(Look) : StatusColors.Line(Look);
            canvas.StrokeSize = 4;
            canvas.DrawCircle(cx, cy, r);
        }
        if (Look == LinkVisual.Busy) Glyphs.Arc(canvas, cx, cy, r, t, main, 4);
        if (Look == LinkVisual.Retry && !Still)
        {
            float left = 1 - t / (float)Countdown;
            canvas.StrokeColor = main;
            canvas.StrokeSize = 4;
            if (left > 0.995f) canvas.DrawCircle(cx, cy, r);
            else if (left > 0.01f) canvas.DrawArc(cx - r, cy - r, 2 * r, 2 * r, 90, 90 - 360 * left, true, false);
        }
        Glyphs.Draw(canvas, Glyph, cx, cy, size * (solid ? 0.56f : 0.46f) * scale, solid ? Colors.White : main, solid ? 3 : 2.3f);
    }
}

/// <summary>Đường nối hai máy: chấm chạy theo chiều truyền, liền nét khi đã khớp.</summary>
public sealed class LinkTrack : MotionView
{
    public static readonly BindableProperty LookProperty = Property<LinkTrack, LinkVisual>(nameof(Look), LinkVisual.Off);
    public static readonly BindableProperty ReverseProperty = Property<LinkTrack, bool>(nameof(Reverse), false, restart: false);

    public LinkVisual Look { get => (LinkVisual)GetValue(LookProperty); set => SetValue(LookProperty, value); }
    public bool Reverse { get => (bool)GetValue(ReverseProperty); set => SetValue(ReverseProperty, value); }

    protected override double Duration => Look == LinkVisual.Busy ? double.PositiveInfinity : 0;

    public override void Draw(ICanvas canvas, RectF area)
    {
        canvas.FillColor = Look switch
        {
            LinkVisual.Off => Color.FromArgb("#cbd5e1"),
            LinkVisual.Waiting or LinkVisual.Retry => Color.FromArgb("#f59e0b"),
            LinkVisual.Error => Color.FromArgb("#f87171"),
            _ => StatusColors.Fill(Look),
        };
        if (Look == LinkVisual.Done)
        {
            canvas.FillRoundedRectangle(area.X, area.Center.Y - 2, area.Width, 4, 2);
            return;
        }
        const float gap = 14, dot = 2.6f;
        float shift = Look == LinkVisual.Busy && !Still ? Elapsed * 26 % gap : gap / 2;
        if (Reverse) shift = gap - shift;
        for (float x = area.X + shift; x < area.Right + gap; x += gap)
            if (x >= area.X + dot && x <= area.Right - dot) canvas.FillCircle(x, area.Center.Y, dot);
    }
}

/// <summary>Vòng xoay nhỏ cạnh chữ hoặc trong nút.</summary>
public sealed class SpinnerView : MotionView
{
    public static readonly BindableProperty ColorProperty = Property<SpinnerView, Color>(nameof(Color), Color.FromArgb("#2563eb"), restart: false);
    public Color Color { get => (Color)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    protected override double Duration => double.PositiveInfinity;

    public override void Draw(ICanvas canvas, RectF area)
    {
        float size = Math.Min(area.Width, area.Height), stroke = Math.Max(1.6f, size * 0.13f), r = (size - stroke) / 2 - 0.5f;
        canvas.StrokeColor = Color.WithAlpha(0.22f);
        canvas.StrokeSize = stroke;
        canvas.DrawCircle(area.Center.X, area.Center.Y, r);
        Glyphs.Arc(canvas, area.Center.X, area.Center.Y, r, Elapsed, Color, stroke);
    }
}

public enum BarMode { Unknown, Running, Paused }

/// <summary>Thanh tiến độ. Unknown: chưa biết tổng nên chạy qua lại, không bịa phần trăm.</summary>
public sealed class SyncBar : MotionView
{
    public static readonly BindableProperty ModeProperty = Property<SyncBar, BarMode>(nameof(Mode), BarMode.Unknown);
    public static readonly BindableProperty ValueProperty = Property<SyncBar, double>(nameof(Value), 0d, restart: false);
    private float _shown;

    public BarMode Mode { get => (BarMode)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    protected override double Duration => Mode == BarMode.Paused ? 0 : double.PositiveInfinity;

    public override void Draw(ICanvas canvas, RectF area)
    {
        float w = area.Width, h = area.Height, r = h / 2;
        canvas.FillColor = Color.FromArgb("#e2e8f0");
        canvas.FillRoundedRectangle(area, r);
        var clip = new PathF();
        clip.AppendRoundedRectangle(area, r);
        canvas.SaveState();
        canvas.ClipPath(clip);
        canvas.FillColor = Color.FromArgb(Mode == BarMode.Paused ? "#f59e0b" : "#2563eb");
        if (Mode == BarMode.Unknown)
        {
            float part = w * 0.35f, at = Still ? 0.5f : Elapsed / 1.3f % 1;
            canvas.FillRoundedRectangle(area.X - part + at * (w + part), area.Y, part, h, r);
            _shown = 0;
        }
        else
        {
            float target = (float)Math.Clamp(Value, 0, 1);
            _shown = Still || Mode == BarMode.Paused || target < _shown ? target : _shown + (target - _shown) * 0.3f;
            if (_shown > 0) canvas.FillRoundedRectangle(area.X, area.Y, Math.Max(h, w * _shown), h, r);
            if (Mode == BarMode.Running && !Still && w * _shown > 24)
            {
                float fill = w * _shown, sheen = Math.Min(60, fill * 0.4f), x = -sheen + Elapsed / 1.5f % 1 * (fill + sheen);
                float left = Math.Max(0, x), right = Math.Min(fill, x + sheen);
                canvas.FillColor = Colors.White.WithAlpha(0.35f);
                if (right > left) canvas.FillRectangle(area.X + left, area.Y, right - left, h);
            }
        }
        canvas.RestoreState();
    }
}

/// <summary>Vòng lan ra quanh máy đang được tìm.</summary>
public sealed class PulseView : MotionView
{
    public static readonly BindableProperty ActiveProperty = Property<PulseView, bool>(nameof(Active), false);
    public bool Active { get => (bool)GetValue(ActiveProperty); set => SetValue(ActiveProperty, value); }

    protected override double Duration => Active ? double.PositiveInfinity : 0;

    public override void Draw(ICanvas canvas, RectF area)
    {
        if (!Active || Still) return;
        float t = Elapsed / 1.5f % 1, inset = area.Width * 0.16f * (1 - t);
        canvas.FillColor = Color.FromArgb("#93c5fd").WithAlpha(0.5f * (1 - t));
        canvas.FillRoundedRectangle(area.X + inset, area.Y + inset, area.Width - 2 * inset, area.Height - 2 * inset, 17);
    }
}

/// <summary>Mục vừa thêm trượt nhẹ vào danh sách; mục cũ được cuộn lại thì đứng yên.</summary>
public sealed class EnterBehavior : Behavior<VisualElement>
{
    protected override void OnAttachedTo(VisualElement view)
    {
        base.OnAttachedTo(view);
        view.BindingContextChanged += OnContext;
        OnContext(view, EventArgs.Empty);
    }

    protected override void OnDetachingFrom(VisualElement view)
    {
        view.BindingContextChanged -= OnContext;
        base.OnDetachingFrom(view);
    }

    private static async void OnContext(object? sender, EventArgs e)
    {
        var view = (VisualElement)sender!;
        view.CancelAnimations();
        (view.Opacity, view.TranslationY) = (1, 0);
        if (view.BindingContext is not ViewModels.ActivityItem { IsNew: true } || Motion.Reduced) return;
        (view.Opacity, view.TranslationY) = (0.2, -10);
        await Task.WhenAll(view.FadeToAsync(1, 300, Easing.CubicOut), view.TranslateToAsync(0, 0, 300, Easing.CubicOut));
    }
}
