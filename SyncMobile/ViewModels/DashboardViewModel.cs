using System.Collections.ObjectModel;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncMobile.Controls;
using SyncMobile.Core.Protocol;
using SyncMobile.Core.Sync;
using SyncMobile.Services;

namespace SyncMobile.ViewModels;

/// <summary>Lost: đứt giữa chừng, đang chờ điện thoại tự nối lại. Off: chưa nối, hoặc người dùng đã bấm ngắt.</summary>
public enum PhoneState { Off, Checking, Syncing, Online, Lost }

/// <summary>Một điện thoại đã ghép trong cửa sổ quản lý (PC).</summary>
public partial class DeviceItem : ObservableObject
{
    public DeviceItem(PairedPhone phone)
    {
        Phone = phone;
        Feed = new ProgressFeed(ShowProgress);
    }

    public PairedPhone Phone { get; private set; }
    public ProgressFeed Feed { get; }
    public string Name => Phone.Name;
    public string Folder => Phone.Folder;
    public ObservableCollection<ActivityItem> Activities { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(StateColor), nameof(DotColor), nameof(PillColor), nameof(Icon), nameof(TileColor), nameof(NameColor),
        nameof(Visual), nameof(Glyph), nameof(IsWorking), nameof(IsQuiet), nameof(IsSyncing), nameof(LineColor), nameof(StatusTitle), nameof(StatusSub),
        nameof(HasBar), nameof(BarMode))]
    public partial PhoneState State { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(Glyph), nameof(StatusTitle), nameof(StatusSub), nameof(HasBar), nameof(BarValue), nameof(PercentText),
        nameof(FileText), nameof(RowText))]
    public partial SyncProgress? Progress { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusSub))]
    public partial DateTime? SyncedAt { get; set; }

    public bool IsOnline => State is PhoneState.Checking or PhoneState.Syncing or PhoneState.Online;

    public void Connected()
    {
        Progress = null;
        State = PhoneState.Checking;
    }

    public void Disconnected(bool lost)
    {
        Feed.Clear();
        if (Progress?.Phase != SyncPhase.Syncing) Progress = null;
        State = lost ? PhoneState.Lost : PhoneState.Off;
    }

    private void ShowProgress(SyncProgress p)
    {
        if (!IsOnline) return;
        Progress = p;
        if (p.Phase == SyncPhase.Done) SyncedAt = DateTime.Now;
        State = p.Phase switch
        {
            SyncPhase.Scanning => PhoneState.Checking,
            SyncPhase.Syncing => PhoneState.Syncing,
            _ => PhoneState.Online,
        };
    }

    private const int MaxActivities = 12;
    private readonly List<ActivityItem> _incoming = [];

    /// <summary>Gom các dòng đến dồn dập, mỗi 0,4 giây đưa lên một lần: chép hàng nghìn tệp vẫn đọc được.</summary>
    public async void Add(ActivityItem item)
    {
        _incoming.Add(item);
        if (_incoming.Count > MaxActivities) _incoming.RemoveAt(0);
        if (_incoming.Count > 1) return;
        await Task.Delay(400);
        foreach (var x in _incoming) Activities.Insert(0, x);
        _incoming.Clear();
        while (Activities.Count > MaxActivities) Activities.RemoveAt(MaxActivities);
        HasActivities = true;
    }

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

    public LinkVisual Visual => State switch
    {
        PhoneState.Checking or PhoneState.Syncing => LinkVisual.Busy,
        PhoneState.Online => LinkVisual.Done,
        PhoneState.Lost => LinkVisual.Waiting,
        _ => LinkVisual.Off,
    };

    public string Glyph => State switch
    {
        PhoneState.Checking => Glyphs.Find,
        PhoneState.Syncing => Progress?.ToPc == false ? Glyphs.Up : Glyphs.Down,
        PhoneState.Online => Glyphs.Check,
        PhoneState.Lost => Glyphs.Retry,
        _ => Glyphs.Pause,
    };

    public string StateText => State switch
    {
        PhoneState.Checking => "Đang kiểm tra…",
        PhoneState.Syncing when Progress is { } p => $"{SyncText.Verb(p, onPhone: false)} {SyncText.Count(p.Done)}/{SyncText.Count(p.Total)}",
        PhoneState.Online => "Đã đồng bộ",
        PhoneState.Lost => "Mất kết nối",
        _ => "Chưa kết nối",
    };

    public string StatusTitle => State switch
    {
        PhoneState.Checking => "Đang kiểm tra tệp…",
        PhoneState.Syncing when Progress is { } p => SyncText.Title(p, onPhone: false),
        PhoneState.Online => "Đã đồng bộ xong",
        PhoneState.Lost => "Mất kết nối với điện thoại",
        _ => "Chưa kết nối",
    };

    public string StatusSub => State switch
    {
        PhoneState.Checking => "Điện thoại vừa kết nối, đang so sánh hai bên",
        PhoneState.Syncing when Progress is { } p => $"{SyncText.Count(p.Done)}/{SyncText.Count(p.Total)} tệp",
        PhoneState.Online => $"Cập nhật lúc {SyncedAt:HH:mm}. Thay đổi ở hai bên sẽ tự đồng bộ.",
        PhoneState.Lost => (Progress is { } p ? $"Đã xong {SyncText.Count(p.Done)}/{SyncText.Count(p.Total)} tệp. " : "") + "Đang chờ điện thoại nối lại. Thay đổi trên máy tính vẫn được ghi nhớ.",
        _ => "Đang chờ điện thoại mở SyncMobile và kết nối",
    };

    public bool IsWorking => Visual == LinkVisual.Busy;
    public bool IsQuiet => !IsWorking;
    public bool IsSyncing => State == PhoneState.Syncing;
    public bool HasBar => IsWorking || State == PhoneState.Lost && Progress is not null;
    public BarMode BarMode => State switch { PhoneState.Syncing => BarMode.Running, PhoneState.Lost => BarMode.Paused, _ => BarMode.Unknown };
    public double BarValue => Progress is { Phase: SyncPhase.Syncing } p ? SyncText.Fraction(p) : 0;
    public string PercentText => Progress is { } p ? SyncText.Percent(p) : "";
    public string FileText => Progress?.Path ?? "";
    public string RowText => Progress is { } p ? SyncText.Verb(p, onPhone: false) + " " : "";

    public Color StateColor => StatusColors.Text(Visual);
    public Color DotColor => Color.FromArgb(State switch { PhoneState.Online => "#16a34a", PhoneState.Lost => "#d97706", _ => "#94a3b8" });
    public Color PillColor => StatusColors.Tint(Visual);
    public Color LineColor => StatusColors.Line(Visual);
    public Color TileColor => Color.FromArgb(IsOnline ? "#dbeafe" : "#e2e8f0");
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
                host.Connected += p => OnUi(() => Change(p, d => d.Connected()));
                host.Lost += p => OnUi(() => Change(p, d => d.Disconnected(lost: true)));
                host.Disconnected += p => OnUi(() => Change(p, d => { if (d.State != PhoneState.Lost) d.Disconnected(lost: false); }));
                host.Progress += (p, x) => OnUi(() => Find(p)?.Feed.Post(x));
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
        if (Pairing.IsOpen) Pairing.ShowPaired(phone.Name);
        else _ = ShowNotice($"Đã ghép với {phone.Name}");
    }

    private void Change(PairedPhone phone, Action<DeviceItem> change)
    {
        if (Find(phone) is not { } d) return;
        change(d);
        Update(d);
    }

    private void AddActivity(PairedPhone phone, FileActivity a)
    {
        if (Find(phone) is not { } d) return;
        var time = DateTime.Now.ToString("  ·  HH:mm");
        d.Add(a.Kind switch
        {
            ActivityKind.Received => new("ic_down.png", "Đã nhận ", a.Path, " từ điện thoại", time),
            ActivityKind.Sent => new("ic_up.png", "Đã gửi ", a.Path, " sang điện thoại", time),
            ActivityKind.Deleted => new("ic_warn.png", "Đã xoá theo điện thoại (vào thùng rác) ", a.Path, "", time),
            _ => new("ic_warn.png", "Hai bên cùng sửa, giữ cả hai bản ", a.Path, "", time),
        });
    }

    private void Update(DeviceItem d)
    {
        if (_service.Host is not { } host) return;
        var store = host.StoreFor(d.Phone);
        var snap = store.LoadBase();
        var unanswered = store.LoadJournal() is { SessionOpen: var open, Pending: var pending }
            ? pending.Where(p => p.Value is null).Select(p => p.Key).Order(StringComparer.CurrentCulture).ToArray() : [];
        if (!unanswered.SequenceEqual(d.Unanswered)) d.Unanswered = unanswered;
        d.Summary = snap.Count == 0 ? "Chưa có tệp nào" : $"{SyncText.Count(snap.Count)} tệp · {FormatSize(snap.Files.Sum(f => f.Size))}";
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
        < 1 << 20 => (bytes / 1024.0).ToString("0", SyncText.Vietnamese) + " KB",
        < 1L << 30 => (bytes / 1048576.0).ToString("0.#", SyncText.Vietnamese) + " MB",
        _ => (bytes / 1073741824.0).ToString("0.#", SyncText.Vietnamese) + " GB",
    };
}
