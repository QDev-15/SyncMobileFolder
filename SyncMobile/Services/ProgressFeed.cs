using System.Diagnostics;
using SyncMobile.Core.Sync;

namespace SyncMobile.Services;

/// <summary>
/// Đưa tiến độ từ luồng mạng về luồng giao diện: tối đa khoảng 10 lần mỗi giây, chỉ lấy con số mới nhất,
/// và "đang đồng bộ" hiện ít nhất 0,6 giây để không nhấp nháy khi chỉ có một tệp nhỏ.
/// </summary>
public sealed class ProgressFeed(Action<SyncProgress> show)
{
    private const int MinShown = 600, Every = 100;
    private readonly Lock _lock = new();
    private SyncProgress? _next;
    private bool _pumping;
    private int _version;

    public void Post(SyncProgress progress)
    {
        lock (_lock)
        {
            _next = progress;
            if (_pumping) return;
            _pumping = true;
        }
        MainThread.BeginInvokeOnMainThread(Pump);
    }

    /// <summary>Kết nối đã dừng: bỏ con số còn chờ, không để nó hiện sau thông báo mất kết nối.</summary>
    public void Clear()
    {
        lock (_lock) { _next = null; _version++; }
    }

    private async void Pump()
    {
        SyncPhase? phase = null;
        long since = 0;
        while (true)
        {
            SyncProgress? p;
            int version;
            lock (_lock)
            {
                (p, _next, version) = (_next, null, _version);
                if (p is null && phase != SyncPhase.Syncing) { _pumping = false; return; }
            }
            if (p is not null)
            {
                int left = p.Phase == SyncPhase.Done && phase == SyncPhase.Syncing
                    ? MinShown - (int)Stopwatch.GetElapsedTime(since).TotalMilliseconds : 0;
                if (left > 0) await Task.Delay(left);
                bool stale;
                lock (_lock) stale = version != _version;
                if (stale) { phase = null; continue; }
                if (p.Phase != phase) since = Stopwatch.GetTimestamp();
                phase = p.Phase;
                show(p);
            }
            else
            {
                lock (_lock) if (version != _version || Stopwatch.GetElapsedTime(since).TotalMilliseconds > MinShown) phase = null;
            }
            await Task.Delay(Every);
        }
    }
}
