using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SyncMobile.Core;
using SyncMobile.Core.Protocol;
using SyncMobile.Core.Sync;
using SyncMobile.Storage;
using SyncMobile.ViewModels;

namespace SyncMobile.Services;

/// <summary>Online = đã khớp và đang giữ kết nối; Checking/Syncing = đang có việc để làm.</summary>
public enum LinkState { Off, Connecting, Checking, Syncing, Online, Retrying, Error, Stopping }

/// <summary>Việc người dùng cần làm để hết lỗi.</summary>
public enum ErrorFix { Reconnect, PickFolder, ScanAgain }

/// <summary>
/// Phía ĐIỆN THOẠI: ghép với PC, giữ kết nối, tự nối lại, đổi folder. Mỗi PC đi với đúng MỘT folder trên
/// điện thoại. Thuộc tính chỉ thay đổi trên luồng giao diện nên trang có thể gắn thẳng vào.
/// </summary>
public sealed partial class SyncService(DeviceIdentity identity) : ObservableObject
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2), RetryDelay = TimeSpan.FromSeconds(5);
    private const string AutoConnectKey = "auto_connect";

    private readonly PairRegistry<PairedPc> _pcs = new(Path.Combine(FileSystem.AppDataDirectory, "pcs.json"), p => p.Id);
    private readonly AutoResetEvent _retryNow = new(false);
    private CancellationTokenSource? _stop;
    private Task _loop = Task.CompletedTask;
    private ProgressFeed? _feed;
    private int _countdown;

    [ObservableProperty] public partial LinkState State { get; private set; }
    [ObservableProperty] public partial string Error { get; private set; } = "";
    [ObservableProperty] public partial ErrorFix Fix { get; private set; }

    /// <summary>Tiến độ lượt đang chạy; khi mất kết nối thì giữ con số lúc đứt để người dùng biết còn bao nhiêu.</summary>
    [ObservableProperty] public partial SyncProgress? Progress { get; private set; }

    /// <summary>Còn mấy giây thì tự thử lại.</summary>
    [ObservableProperty] public partial int RetryIn { get; private set; }

    [ObservableProperty] public partial DateTime? SyncedAt { get; private set; }

    public static double RetrySeconds => RetryDelay.TotalSeconds;
    private ProgressFeed Feed => _feed ??= new ProgressFeed(ShowProgress);
    [ObservableProperty] public partial SyncResult? Last { get; private set; }
    [ObservableProperty] public partial int Sent { get; private set; }
    [ObservableProperty] public partial int Received { get; private set; }

    public ObservableCollection<ActivityItem> Activities { get; } = [];

    /// <summary>PC vừa dùng gần nhất.</summary>
    public PairedPc? Pc => _pcs.All.LastOrDefault();

    public PairedPc? FindKnown(PairingOffer offer) => _pcs.Get(offer.PcId);

    /// <summary>Ghép rồi kết nối luôn. folder = null khi đã từng ghép với PC này (giữ folder cũ).</summary>
    public async Task PairAsync(PairingOffer offer, string? folder)
    {
        await StopAsync();
        var known = folder is null ? _pcs.Get(offer.PcId) : null;
        var link = await LinkAsync();
        _pcs.Set(await Task.Run(() => link.Pair(offer, folder ?? "", known)));
        PcChanged();
        Start();
    }

    /// <summary>Đổi sang folder khác: PC sẽ bỏ nội dung cũ (vào thùng rác) rồi nhận folder mới.</summary>
    public async Task ChangeFolderAsync(string folder)
    {
        if (Pc is not { } pc) return;
        await StopAsync();
        _pcs.Set(pc.WithFolder(folder));
        FolderPicker.Release(pc.Folder, folder);
        PcChanged();
        Start();
    }

    public async Task ForgetAsync()
    {
        if (Pc is not { } pc) return;
        await StopAsync();
        _pcs.Remove(pc.Id);
        PcChanged();
    }

    public void StartIfWanted()
    {
        if (Pc is not null && Preferences.Default.Get(AutoConnectKey, true)) Start();
    }

    public void Start()
    {
        if (_stop is not null || Pc is not { } pc) return;
        Preferences.Default.Set(AutoConnectKey, true);
        var stop = _stop = new CancellationTokenSource();
        Progress = null;
        State = LinkState.Connecting;
        SyncForegroundService.Start(pc.Name);
        _ = Permissions.RequestAsync<Permissions.PostNotifications>(); // Android 13+: không xin thì thông báo nền không hiện
        _loop = RunAsync(pc, stop);
    }

    /// <summary>Người dùng chủ động ngắt: lần mở app sau không tự nối.</summary>
    public Task DisconnectAsync()
    {
        Preferences.Default.Set(AutoConnectKey, false);
        return StopAsync();
    }

    public void RetryNow() => _retryNow.Set();

    private async Task StopAsync()
    {
        if (_stop is null) return;
        State = LinkState.Stopping;
        _stop.Cancel();
        await _loop;
    }

    private async Task RunAsync(PairedPc pc, CancellationTokenSource stop)
    {
        try
        {
            var link = await LinkAsync();
            await Task.Factory.StartNew(() => Loop(link, pc, stop.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            State = LinkState.Off;
        }
        catch (Exception ex)
        {
            Error = SyncText.Error(ex);
            Fix = ex switch
            {
                NotPairedException => ErrorFix.ScanAgain,
                FolderUnavailableException or SyncRefusedException { PhoneFolderReplaced: true } => ErrorFix.PickFolder,
                _ => ErrorFix.Reconnect,
            };
            State = LinkState.Error;
        }
        finally
        {
            Feed.Clear();
            _stop = null;
            stop.Dispose();
            SyncForegroundService.Stop();
        }
    }

    private void Loop(PhoneLink link, PairedPc pc, CancellationToken ct)
    {
        var fs = new SafFileSystem(pc.Folder);
        var store = new SafPairStore(fs, pc.Id);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                link.Run(pc, fs, store, Interval, r => MainThread.BeginInvokeOnMainThread(() => Show(r)), ct, Feed.Post);
            }
            catch (Exception ex) when (ex is System.IO.IOException or SyncFileException && !ct.IsCancellationRequested)
            {
                Feed.Clear();
                _retryNow.Reset();
                MainThread.BeginInvokeOnMainThread(() => Lost(SyncText.Error(ex)));
                WaitHandle.WaitAny([ct.WaitHandle, _retryNow], RetryDelay);
                MainThread.BeginInvokeOnMainThread(() => { if (Running) State = LinkState.Connecting; });
            }
        }
    }

    private bool Running => _stop is { IsCancellationRequested: false };

    private void ShowProgress(SyncProgress p)
    {
        if (!Running) return;
        Progress = p;
        if (p.Phase == SyncPhase.Done) SyncedAt = DateTime.Now;
        State = p.Phase switch
        {
            SyncPhase.Scanning => LinkState.Checking,
            SyncPhase.Syncing => LinkState.Syncing,
            _ => LinkState.Online,
        };
        Notify();
    }

    private async void Lost(string message)
    {
        if (!Running) return;
        Error = message;
        if (Progress?.Phase != SyncPhase.Syncing) Progress = null;
        RetryIn = (int)RetryDelay.TotalSeconds;
        State = LinkState.Retrying;
        var version = ++_countdown;
        while (RetryIn > 1)
        {
            await Task.Delay(1000);
            if (version != _countdown || State != LinkState.Retrying) return;
            RetryIn--;
        }
    }

    partial void OnStateChanged(LinkState value) => Notify();

    /// <summary>Thông báo của hệ thống nói cùng lời, cùng con số với trang chính.</summary>
    private void Notify()
    {
        if (!Running || Pc is not { } pc) return;
        var p = Progress;
        switch (State)
        {
            case LinkState.Connecting: SyncForegroundService.Update("Đang tìm máy tính…", pc.Name); break;
            case LinkState.Checking: SyncForegroundService.Update("Đang kiểm tra tệp…", $"Đã kết nối với {pc.Name}", indeterminate: true); break;
            case LinkState.Syncing when p is not null:
                SyncForegroundService.Update($"{SyncText.Verb(p, onPhone: true)} {SyncText.Count(p.Done)}/{SyncText.Count(p.Total)} tệp", $"{pc.Name} · {SyncText.Percent(p)}", p.Done, p.Total); break;
            case LinkState.Online: SyncForegroundService.Update("Đã đồng bộ xong", $"Đang giữ kết nối với {pc.Name}"); break;
            case LinkState.Retrying: SyncForegroundService.Update($"Mất kết nối với {pc.Name}", "Đang tự thử lại"); break;
        }
    }

    private void Show(SyncResult r)
    {
        if (_stop is null) return;
        var skipped = r.Skipped.Select(s => s.Path).ToHashSet();
        var renamed = r.Plan.Conflicts.Select(c => c.ConflictPath).Concat(r.Plan.Conflicts.Select(c => c.Path)).ToHashSet();
        var now = DateTime.Now.ToString("  ·  HH:mm");
        foreach (var op in r.Plan.Ops.Where(o => !skipped.Contains(o.Path)))
        {
            if (op.Kind == SyncOpKind.CopyLocalToRemote) Sent++;
            if (op.Kind == SyncOpKind.CopyRemoteToLocal) Received++;
            if (renamed.Contains(op.Path)) continue;
            Add(op.Kind switch
            {
                SyncOpKind.CopyLocalToRemote => new("ic_up.png", "Đã gửi ", op.Path, "", now),
                SyncOpKind.CopyRemoteToLocal => new("ic_down.png", "Đã nhận ", op.Path, "", now),
                SyncOpKind.DeleteLocal => new("ic_warn.png", "Đã xoá theo PC ", op.Path, "", now),
                _ => new("ic_warn.png", "Đã xoá trên PC ", op.Path, "", now),
            });
        }
        foreach (var c in r.Plan.Conflicts) Add(new("ic_warn.png", "Hai bên cùng sửa, giữ cả hai bản ", c.Path, "", now));
        Last = r;
    }

    private void Add(ActivityItem item)
    {
        Activities.Insert(0, item);
        while (Activities.Count > 100) Activities.RemoveAt(100);
    }

    private void PcChanged()
    {
        (Last, Sent, Received, Progress, SyncedAt) = (null, 0, 0, null, null);
        Activities.Clear();
        OnPropertyChanged(nameof(Pc));
    }

    private async Task<PhoneLink> LinkAsync() => new(await identity.GetKeyAsync(), identity.DeviceName);
}
