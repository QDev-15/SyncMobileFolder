using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SyncMobile.Core;
using SyncMobile.Core.Protocol;
using SyncMobile.Core.Sync;
using SyncMobile.Storage;
using SyncMobile.ViewModels;

namespace SyncMobile.Services;

public enum LinkState { Off, Connecting, Online, Retrying, Error }

/// <summary>
/// Phía ĐIỆN THOẠI: ghép với PC, giữ kết nối, tự nối lại, đổi folder. Mỗi PC đi với đúng MỘT folder trên
/// điện thoại. Thuộc tính chỉ thay đổi trên luồng giao diện nên trang có thể gắn thẳng vào.
/// </summary>
public sealed partial class SyncService(DeviceIdentity identity) : ObservableObject
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2), RetryDelay = TimeSpan.FromSeconds(5);
    private const string AutoConnectKey = "auto_connect";

    private readonly PairRegistry<PairedPc> _pcs = new(Path.Combine(FileSystem.AppDataDirectory, "pcs.json"), p => p.Id);
    private CancellationTokenSource? _stop;
    private Task _loop = Task.CompletedTask;

    [ObservableProperty] public partial LinkState State { get; private set; }
    [ObservableProperty] public partial string Error { get; private set; } = "";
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
        State = LinkState.Connecting;
        SyncForegroundService.Start(pc.Name);
        _loop = RunAsync(pc, stop);
    }

    /// <summary>Người dùng chủ động ngắt: lần mở app sau không tự nối.</summary>
    public Task DisconnectAsync()
    {
        Preferences.Default.Set(AutoConnectKey, false);
        return StopAsync();
    }

    private async Task StopAsync()
    {
        _stop?.Cancel();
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
            Error = ex.Message;
            State = LinkState.Error;
        }
        finally
        {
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
                link.Run(pc, fs, store, Interval, r => MainThread.BeginInvokeOnMainThread(() => Show(r)), ct);
            }
            catch (Exception ex) when (ex is System.IO.IOException or SyncFileException && !ct.IsCancellationRequested)
            {
                MainThread.BeginInvokeOnMainThread(() => { Error = ex.Message; if (_stop is not null) State = LinkState.Retrying; });
                ct.WaitHandle.WaitOne(RetryDelay);
            }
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
        State = LinkState.Online;
    }

    private void Add(ActivityItem item)
    {
        Activities.Insert(0, item);
        while (Activities.Count > 100) Activities.RemoveAt(100);
    }

    private void PcChanged()
    {
        (Last, Sent, Received) = (null, 0, 0);
        Activities.Clear();
        OnPropertyChanged(nameof(Pc));
    }

    private async Task<PhoneLink> LinkAsync() => new(await identity.GetKeyAsync(), identity.DeviceName);
}
