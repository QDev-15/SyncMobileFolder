using System.Collections.ObjectModel;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncMobile.Core.Protocol;
using SyncMobile.Services;

namespace SyncMobile.ViewModels;

/// <summary>Một điện thoại đã ghép trong cửa sổ quản lý (PC).</summary>
public partial class DeviceItem(PairedPhone phone) : ObservableObject
{
    public PairedPhone Phone { get; private set; } = phone;
    public string Name => Phone.Name;
    public string Folder => Phone.Folder;
    public ObservableCollection<ActivityItem> Activities { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(StateColor), nameof(DotColor), nameof(PillColor), nameof(Icon), nameof(NameColor))]
    public partial bool IsOnline { get; set; }

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial bool HasActivities { get; set; }

    /// <summary>Thay đổi của PC chưa kịp gửi lần trước, chờ người dùng trả lời.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQuestion), nameof(QuestionText), nameof(QuestionFiles))]
    public partial IReadOnlyList<string> Unanswered { get; set; } = [];

    public bool HasQuestion => Unanswered.Count > 0;
    public string QuestionText => $"PC đang thay đổi {Unanswered.Count} file thì mất kết nối. Đồng bộ các thay đổi này sang điện thoại?";
    public string QuestionFiles => string.Join("\n", Unanswered.Take(6)) + (Unanswered.Count > 6 ? $"\n… và {Unanswered.Count - 6} file khác" : "");

    public string StateText => IsOnline ? "Đang kết nối" : "Chưa kết nối";
    public Color StateColor => Color.FromArgb(IsOnline ? "#15803d" : "#64748b");
    public Color DotColor => Color.FromArgb(IsOnline ? "#16a34a" : "#94a3b8");
    public Color PillColor => Color.FromArgb(IsOnline ? "#dcfce7" : "#e2e8f0");
    public string Icon => IsOnline ? "ic_phone_blue.png" : "ic_phone_gray.png";
    public Color NameColor => Color.FromArgb(IsOnline ? "#0f172a" : "#475569");

    public void Rename(PairedPhone phone)
    {
        Phone = phone;
        OnPropertyChanged(nameof(Name));
    }
}

/// <summary>Cửa sổ quản lý trên PC (docs/DESIGN.md §7.1).</summary>
public partial class DashboardViewModel : ObservableObject
{
    private readonly PcSyncService _service;
    private int _noticeVersion;
    private bool _started;

    public DashboardViewModel(PcSyncService service)
    {
        _service = service;
        Pairing = new PairingViewModel(service);
        foreach (var phone in service.Phones.All) Devices.Add(new DeviceItem(phone));
        if (Devices.Count > 0) Select(Devices[0]);
    }

    public ObservableCollection<DeviceItem> Devices { get; } = [];
    public PairingViewModel Pairing { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(IsEmpty))]
    public partial DeviceItem? Selected { get; set; }

    public bool HasSelection => Selected is not null;
    public bool IsEmpty => Selected is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; set; } = "";
    public bool HasNotice => Notice.Length > 0;

    /// <summary>Lỗi khiến PC không nhận được kết nối nào.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFatal))]
    public partial string Fatal { get; set; } = "";
    public bool HasFatal => Fatal.Length > 0;

    public async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        try
        {
            await _service.StartAsync(host =>
            {
                host.Paired += p => OnUi(() => OnPaired(p));
                host.Connected += p => OnUi(() => SetOnline(p, true));
                host.Disconnected += p => OnUi(() => SetOnline(p, false));
                host.Activity += (p, a) => OnUi(() => AddActivity(p, a));
            });
        }
        catch (SocketException)
        {
            Fatal = "Không mở được cổng 45500 nên điện thoại chưa nối được. Có thể SyncMobile đang mở ở cửa sổ khác; hãy đóng rồi mở lại.";
            return;
        }
        foreach (var d in Devices) Update(d);
        Application.Current!.Dispatcher.StartTimer(TimeSpan.FromSeconds(3), () =>
        {
            foreach (var d in Devices) Update(d);
            return true;
        });
    }

    private static void OnUi(Action action) => MainThread.BeginInvokeOnMainThread(action);
    private DeviceItem? Find(PairedPhone p) => Devices.FirstOrDefault(d => d.Phone.Id == p.Id);

    private void OnPaired(PairedPhone phone)
    {
        var item = Find(phone);
        if (item is null) Devices.Add(item = new DeviceItem(phone));
        else item.Rename(phone);
        Select(item);
        Pairing.Close();
        _ = ShowNotice($"Đã ghép với {phone.Name}");
    }

    private void SetOnline(PairedPhone phone, bool online)
    {
        if (Find(phone) is not { } d) return;
        d.IsOnline = online;
        Update(d);
    }

    private void AddActivity(PairedPhone phone, FileActivity a)
    {
        if (Find(phone) is not { } d) return;
        var time = DateTime.Now.ToString("  ·  HH:mm");
        d.Activities.Insert(0, a.Kind switch
        {
            ActivityKind.Received => new("ic_down.png", "Đã nhận ", a.Path, " từ điện thoại", time),
            ActivityKind.Sent => new("ic_up.png", "Đã gửi ", a.Path, " sang điện thoại", time),
            ActivityKind.Deleted => new("ic_warn.png", "Đã xoá theo điện thoại (vào thùng rác) ", a.Path, "", time),
            _ => new("ic_warn.png", "Hai bên cùng sửa, giữ cả hai bản ", a.Path, "", time),
        });
        while (d.Activities.Count > 12) d.Activities.RemoveAt(12);
        d.HasActivities = true;
    }

    private void Update(DeviceItem d)
    {
        if (_service.Host is not { } host) return;
        var store = host.StoreFor(d.Phone);
        var snap = store.LoadBase();
        var unanswered = store.LoadJournal() is { SessionOpen: var open, Pending: var pending }
            ? pending.Where(p => p.Value is null).Select(p => p.Key).Order(StringComparer.CurrentCulture).ToArray() : [];
        if (!unanswered.SequenceEqual(d.Unanswered)) d.Unanswered = unanswered;
        d.Summary = snap.Count == 0 ? "Chưa có tệp nào" : $"{snap.Count:N0} tệp · {FormatSize(snap.Files.Sum(f => f.Size))}";
    }

    [RelayCommand]
    private void Select(DeviceItem device)
    {
        if (Selected is not null) Selected.IsSelected = false;
        Selected = device;
        device.IsSelected = true;
    }

    [RelayCommand] private void AddPhone() => Pairing.Open();
    [RelayCommand] private void SendPending() => Answer(true);
    [RelayCommand] private void DiscardPending() => Answer(false);

    private void Answer(bool send)
    {
        if (Selected is not { } d || _service.Host is not { } host) return;
        host.StoreFor(d.Phone).Answer(send, d.Unanswered);
        Update(d);
        _ = ShowNotice(send ? "Sẽ đồng bộ sang điện thoại khi có kết nối" : "Sẽ lấy theo điện thoại, bản trên PC vào thùng rác");
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (Selected is not { } d) return;
        if (!Directory.Exists(d.Folder)) { _ = ShowNotice("Folder không còn trên máy. Kết nối điện thoại để chép lại."); return; }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(d.Folder) { UseShellExecute = true });
    }

    [RelayCommand]
    private async Task UnpairAsync()
    {
        if (Selected is not { } d || _service.Host is not { } host) return;
        var page = Application.Current!.Windows[0].Page!;
        if (!await page.DisplayAlertAsync("Gỡ ghép đôi?", $"{d.Name} sẽ không kết nối được nữa cho tới khi quét mã lại. File ở hai bên giữ nguyên.", "Gỡ", "Huỷ")) return;
        await Task.Run(() => host.Unpair(d.Phone.Id));
        Devices.Remove(d);
        Selected = null;
        if (Devices.Count > 0) Select(Devices[0]);
    }

    private async Task ShowNotice(string text)
    {
        var version = ++_noticeVersion;
        Notice = text;
        await Task.Delay(3500);
        if (version == _noticeVersion) Notice = "";
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1 << 20 => $"{bytes / 1024.0:0} KB",
        < 1L << 30 => $"{bytes / 1048576.0:0.#} MB",
        _ => $"{bytes / 1073741824.0:0.#} GB",
    };
}
