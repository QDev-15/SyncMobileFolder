using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncMobile.Controls;
using SyncMobile.Core.Protocol;
using SyncMobile.Core.Sync;
using SyncMobile.Phone;
using SyncMobile.Services;
using SyncMobile.Storage;

namespace SyncMobile.ViewModels;

/// <summary>Trang chính trên điện thoại (mockup MobileHome) và các bước ghép đôi, đổi folder.</summary>
public partial class HomeViewModel : ObservableObject
{
    private readonly DeviceIdentity _identity;

    public HomeViewModel(DeviceIdentity identity, SyncService sync)
    {
        _identity = identity;
        Sync = sync;
        Sync.PropertyChanged += (_, _) => Refresh();
    }

    public SyncService Sync { get; }

    private static INavigation Nav => Application.Current!.Windows[0].Page!.Navigation;
    private static Page Top => Nav.NavigationStack[^1];

    // ----- Trang chính -----

    public bool HasPc => Sync.Pc is not null;
    public bool NoPc => !HasPc;
    public string PcName => Sync.Pc?.Name ?? "";
    public string DeviceName => _identity.DeviceName;
    public string FolderName => Sync.Pc is { } pc ? FolderPicker.Describe(pc.Folder) : "";
    public bool IsOn => Sync.State is not (LinkState.Off or LinkState.Error);

    private SyncProgress? Now => Sync.Progress;

    public LinkVisual Visual => Sync.State switch
    {
        LinkState.Off => LinkVisual.Off,
        LinkState.Online => LinkVisual.Done,
        LinkState.Retrying => LinkVisual.Retry,
        LinkState.Error => LinkVisual.Error,
        _ => LinkVisual.Busy,
    };

    public string Glyph => Sync.State switch
    {
        LinkState.Connecting => Glyphs.Wifi,
        LinkState.Checking => Glyphs.Find,
        LinkState.Syncing => Now?.ToPc == false ? Glyphs.Down : Glyphs.Up,
        LinkState.Online => Glyphs.Check,
        LinkState.Retrying => Glyphs.Retry,
        LinkState.Error => Glyphs.Alert,
        _ => Glyphs.Pause,
    };

    public string StatusTitle => Sync.State switch
    {
        LinkState.Connecting => "Đang tìm máy tính…",
        LinkState.Checking => "Đang kiểm tra tệp…",
        LinkState.Syncing when Now is { } p => SyncText.Title(p, onPhone: true),
        LinkState.Online => "Đã đồng bộ xong",
        LinkState.Retrying => "Mất kết nối",
        LinkState.Error => "Đã dừng đồng bộ",
        LinkState.Stopping => "Đang ngắt kết nối…",
        _ => "Đã ngắt kết nối",
    };

    public string StatusSub => Sync.State switch
    {
        LinkState.Connecting => "Hai máy cần cùng mạng Wi-Fi",
        LinkState.Checking => Now?.Done > 0 ? $"Đã xem {SyncText.Count(Now.Done)} tệp" : "Đang so sánh hai máy",
        LinkState.Syncing => "Giữ hai máy cùng mạng Wi-Fi",
        LinkState.Online => (Sync.Last is { } r ? $"{SyncText.Count(r.NewBase.Count)} tệp · " : "") + $"cập nhật lúc {Sync.SyncedAt:HH:mm}",
        LinkState.Retrying => $"Tự thử lại sau {Sync.RetryIn} giây",
        LinkState.Error => "Cần bạn xử lý để tiếp tục",
        LinkState.Stopping => "Đang làm nốt tệp dở",
        _ => "Bấm Kết nối để đồng bộ tiếp",
    };

    public Color StatusColor => StatusColors.Text(Visual);
    public bool Receiving => Sync.State == LinkState.Syncing && Now?.ToPc == false;
    public bool IsSearching => Sync.State == LinkState.Connecting;
    public bool IsSyncing => Sync.State == LinkState.Syncing;
    private bool PcReached => Sync.State is LinkState.Checking or LinkState.Syncing or LinkState.Online;
    public string PhoneIcon => IsOn ? "ic_phone_blue.png" : "ic_phone_gray.png";
    public string PcIcon => PcReached ? "ic_computer_blue.png" : "ic_computer_gray.png";
    public Color PhoneTile => Color.FromArgb(IsOn ? "#dbeafe" : "#f1f5f9");
    public Color PcTile => Color.FromArgb(PcReached ? "#dbeafe" : "#f1f5f9");

    public bool HasBar => Sync.State is LinkState.Checking or LinkState.Syncing || WasCut;
    public BarMode BarMode => WasCut ? BarMode.Paused : IsSyncing ? BarMode.Running : BarMode.Unknown;
    public double BarValue => Now is { Phase: SyncPhase.Syncing } p ? SyncText.Fraction(p) : 0;
    public string CountText => Now is { } p ? $"{SyncText.Count(p.Done)}/{SyncText.Count(p.Total)} tệp" : "";
    public string PercentText => Now is { } p ? SyncText.Percent(p) : "";
    public string FileText => Now?.Path ?? "";
    public string SyncingText => Now is { } p ? $"{SyncText.Verb(p, onPhone: true)} {CountText}" : "";
    public string FileIcon => Receiving ? "ic_down.png" : "ic_up.png";

    /// <summary>Đứt khi đang chép dở.</summary>
    public bool WasCut => Sync.State == LinkState.Retrying && Now is not null;
    public string CutText => $"Đã xong {CountText}. Có mạng lại sẽ làm tiếp phần còn lại.";

    public string FolderStatus => Sync.State switch
    {
        LinkState.Off or LinkState.Stopping => "Đang tạm dừng",
        LinkState.Connecting => "Chờ kết nối",
        LinkState.Checking => "Đang so sánh với máy tính",
        LinkState.Syncing => "Đang đồng bộ",
        LinkState.Retrying => WasCut ? $"Còn {SyncText.Count(Now!.Total - Now.Done)} tệp chưa xong" : "Chờ kết nối lại",
        LinkState.Error => "Chưa đồng bộ được",
        _ when Sync.Last is { Skipped.Count: > 0 } r => $"{SyncText.Count(r.NewBase.Count)} tệp · bỏ qua {r.Skipped.Count} tệp",
        _ => $"✓ Đã đồng bộ · {SyncText.Count(Sync.Last?.NewBase.Count ?? 0)} tệp",
    };

    public Color FolderColor => Sync.State == LinkState.Online && Sync.Last?.Skipped.Count > 0 ? StatusColors.Text(LinkVisual.Waiting) : StatusColor;
    /// <summary>Tổng kết chỉ có số sau khi xong một lượt; đang chép thì đã có thanh tiến độ.</summary>
    public bool HasStats => Sync.Last is not null && !IsSyncing && !WasCut;
    public string TotalSize => FormatSize(Sync.Last?.NewBase.Files.Sum(f => f.Size) ?? 0);

    /// <summary>Lỗi, tệp bị bỏ qua, hoặc thay đổi đang chờ PC trả lời.</summary>
    public string Notice
    {
        get
        {
            if (Sync.State == LinkState.Error || Sync.State == LinkState.Retrying && !WasCut) return Sync.Error;
            if (Sync.State != LinkState.Online || Sync.Last is not { } r) return "";
            var lines = r.Skipped.Take(3).Select(s => $"Bỏ qua {s.Path}: {s.Reason}").ToList();
            if (r.Plan.Held.Count > 0) lines.Insert(0, $"{r.Plan.Held.Count} thay đổi trên PC lúc mất kết nối đang chờ trả lời trên màn hình PC.");
            return string.Join("\n", lines);
        }
    }

    public bool HasNotice => Notice.Length > 0;
    public Color NoticeFill => Color.FromArgb(Sync.State == LinkState.Error ? "#fef2f2" : "#fffbeb");
    public Color NoticeLine => StatusColors.Line(Sync.State == LinkState.Error ? LinkVisual.Error : LinkVisual.Waiting);
    public Color NoticeText => StatusColors.Text(Sync.State == LinkState.Error ? LinkVisual.Error : LinkVisual.Waiting);

    // ----- Nút: một nút chính cho việc nên làm, một nút phụ để thoát -----

    public string PrimaryText => Sync.State switch
    {
        LinkState.Off => "Kết nối",
        LinkState.Retrying => "Thử lại ngay",
        LinkState.Error => Sync.Fix switch
        {
            ErrorFix.PickFolder => "Chọn lại folder",
            ErrorFix.ScanAgain => "Quét lại mã QR",
            _ => "Kết nối lại",
        },
        _ => "",
    };

    public string SecondaryText => Sync.State switch
    {
        LinkState.Off or LinkState.Stopping => "",
        LinkState.Connecting => "Huỷ",
        LinkState.Error => Sync.Fix == ErrorFix.Reconnect ? "" : "Kết nối lại",
        _ => "Ngắt kết nối",
    };

    public bool HasPrimary => PrimaryText.Length > 0;
    public bool HasSecondary => SecondaryText.Length > 0;
    public bool IsStopping => Sync.State == LinkState.Stopping;
    public bool NoActivities => Sync.Activities.Count == 0 && !IsSyncing;

    // ----- Thanh dưới -----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnHome), nameof(OnActivity), nameof(OnSettings), nameof(HomeIcon), nameof(ActivityIcon),
        nameof(SettingsIcon), nameof(HomeColor), nameof(ActivityColor), nameof(SettingsColor))]
    public partial string Tab { get; set; } = "home";

    public bool OnHome => Tab == "home";
    public bool OnActivity => Tab == "activity";
    public bool OnSettings => Tab == "settings";
    public string HomeIcon => OnHome ? "ic_home_on.png" : "ic_home_off.png";
    public string ActivityIcon => OnActivity ? "ic_activity_on.png" : "ic_activity_off.png";
    public string SettingsIcon => OnSettings ? "ic_gear_on.png" : "ic_gear_off.png";
    private static Color TabColor(bool on) => Color.FromArgb(on ? "#2563eb" : "#64748b");
    public Color HomeColor => TabColor(OnHome);
    public Color ActivityColor => TabColor(OnActivity);
    public Color SettingsColor => TabColor(OnSettings);

    [RelayCommand] private void ShowTab(string tab) => Tab = tab;

    // ----- Hành động -----

    [RelayCommand]
    private Task PrimaryAsync()
    {
        switch (Sync.State)
        {
            case LinkState.Retrying: Sync.RetryNow(); return Task.CompletedTask;
            case LinkState.Error when Sync.Fix == ErrorFix.PickFolder: return ChangeFolderAsync();
            case LinkState.Error when Sync.Fix == ErrorFix.ScanAgain: return ScanAsync();
            default: Sync.Start(); return Task.CompletedTask;
        }
    }

    [RelayCommand]
    private Task SecondaryAsync()
    {
        if (IsOn) return Sync.DisconnectAsync();
        Sync.Start();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private Task ScanAsync() => Nav.PushAsync(new ScanPage(this));

    public bool IsKnown(PairingOffer offer) => Sync.FindKnown(offer) is not null;

    /// <summary>Đã từng ghép với PC này thì tiếp tục luôn; PC mới thì chọn folder trước. Trả về false nếu cần quét lại.</summary>
    public async Task<bool> OnScannedAsync(PairingOffer offer, Page scan)
    {
        if (IsKnown(offer))
        {
            try { await Sync.PairAsync(offer, null); }
            catch (Exception ex)
            {
                await Top.DisplayAlertAsync("Không kết nối được", SyncText.Error(ex), "Đóng");
                return false;
            }
            await Nav.PopToRootAsync();
            return true;
        }
        await Task.Delay(700); // đủ để thấy "Đã nhận mã"
        if (!Nav.NavigationStack.Contains(scan)) return true; // đã bấm quay lại
        await Nav.PushAsync(new ChooseFolderPage(new ChooseFolderViewModel(offer.PcName, isChange: false, async folder =>
        {
            await Sync.PairAsync(offer, folder);
            await Nav.PopToRootAsync();
        })));
        Nav.RemovePage(scan);
        return true;
    }

    [RelayCommand]
    private Task ChangeFolderAsync() => Sync.Pc is not { } pc ? Task.CompletedTask
        : Nav.PushAsync(new ChooseFolderPage(new ChooseFolderViewModel(pc.Name, isChange: true, async folder =>
        {
            if (folder == pc.Folder)
            {
                await Nav.PopToRootAsync();
                if (Sync.State == LinkState.Error) Sync.Start();
                return;
            }
            if (!await Top.DisplayAlertAsync("Đổi folder?",
                    $"Mọi file đang có trong folder đồng bộ trên {pc.Name} sẽ bị xoá (giữ 30 ngày trong thùng rác), rồi chép folder mới sang.\n\n"
                    + "File trên điện thoại không bị ảnh hưởng.", "Đổi folder", "Huỷ")) return;
            await Sync.ChangeFolderAsync(folder);
            await Nav.PopToRootAsync();
        })));

    [RelayCommand]
    private async Task ForgetAsync()
    {
        if (await Top.DisplayAlertAsync("Gỡ ghép đôi?", $"Điện thoại sẽ ngừng đồng bộ với {PcName}. File ở hai bên giữ nguyên.", "Gỡ", "Huỷ"))
            await Sync.ForgetAsync();
    }

    private void Refresh() => OnPropertyChanged(new PropertyChangedEventArgs(null)); // đọc lại mọi thuộc tính

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1 << 20 => (bytes / 1024.0).ToString("0", SyncText.Vietnamese) + " KB",
        < 1L << 30 => (bytes / 1048576.0).ToString("0.#", SyncText.Vietnamese) + " MB",
        _ => (bytes / 1073741824.0).ToString("0.#", SyncText.Vietnamese) + " GB",
    };
}
