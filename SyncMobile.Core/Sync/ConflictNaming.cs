namespace SyncMobile.Core.Sync;

/// <summary>
/// Đặt tên bản xung đột: "tên (xung đột từ &lt;thiết bị&gt; &lt;ngày giờ&gt;).ext".
/// Dùng mốc thời gian theo UTC để hai bên tính ra CÙNG một tên (kết quả hội tụ).
/// </summary>
public static class ConflictNaming
{
    public static string Make(string path, string device, long modifiedUnixMs)
    {
        var (dir, stem, ext) = PathUtil.Split(path);
        var dt = DateTimeOffset.FromUnixTimeMilliseconds(modifiedUnixMs).UtcDateTime;
        var stamp = dt.ToString("yyyy-MM-dd HHmmss");
        var safeDevice = Sanitize(device);
        return $"{dir}{stem} (xung đột từ {safeDevice} {stamp}){ext}";
    }

    /// <summary>Như <see cref="Make"/>, nhưng thêm _(1), _(2)… cho tới khi không trùng tên đã có.</summary>
    public static string MakeUnique(string path, string device, long modifiedUnixMs, Func<string, bool> taken)
    {
        var first = Make(path, device, modifiedUnixMs);
        if (!taken(first)) return first;
        var (dir, stem, ext) = PathUtil.Split(first);
        for (int n = 1; ; n++)
        {
            var candidate = $"{dir}{stem}_({n}){ext}";
            if (!taken(candidate)) return candidate;
        }
    }

    private static string Sanitize(string device)
    {
        Span<char> buffer = stackalloc char[device.Length];
        for (int i = 0; i < device.Length; i++)
        {
            var c = device[i];
            buffer[i] = c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '-' : c;
        }
        return new string(buffer);
    }
}
