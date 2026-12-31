using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncMobile.Core.Protocol;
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

    public string PcStatus => Sync.State switch
    {
        LinkState.Online => "Đang kết nối",
        LinkState.Connecting => "Đang tìm máy tính…",
        LinkState.Retrying => "Mất kết nối, đang thử lại…",
        LinkState.Error => "Đã dừng vì có lỗi",
        _ => "Đã ngắt kết nối",
    };

    public Color PcColor => Color.FromArgb(Sync.State switch
    {
        LinkState.Online => "#16a34a",
        LinkState.Connecting => "#2563eb",
        LinkState.Off => "#64748b",
        _ => "#b45309",
    });

    public string FolderStatus => Sync.State != LinkState.Online || Sync.Last is not { } r ? "Chưa đồng bộ trong lần mở này"
        : r.Skipped.Count > 0 ? $"{r.NewBase.Count:N0} tệp · bỏ qua {r.Skipped.Count} tệp"
        : $"✓ Đã đồng bộ · {r.NewBase.Count:N0} tệp";

    public Color FolderColor => Color.FromArgb(Sync.State != LinkState.Online ? "#64748b" : Sync.Last?.Skipped.Count > 0 ? "#b45309" : "#16a34a");
    public string TotalSize => FormatSize(Sync.Last?.NewBase.Files.Sum(f => f.Size) ?? 0);

    /// <summary>Lỗi, tệp bị bỏ qua, hoặc thay đổi đang chờ PC trả lời.</summary>
    public string Notice
    {
        get
        {
            if (Sync.State is LinkState.Error or LinkState.Retrying) return Sync.Error;
            if (Sync.State != LinkState.Online || Sync.Last is not { } r) return "";
            var lines = r.Skipped.Take(3).Select(s => $"Bỏ qua {s.Path}: {s.Reason}").ToList();
            if (r.Plan.Held.Count > 0) lines.Insert(0, $"{r.Plan.Held.Count} thay đổi trên PC lúc mất kết nối đang chờ trả lời trên màn hình PC.");
            return string.Join("\n", lines);
        }
    }

    public bool HasNotice => Notice.Length > 0;
    public string ConnectText => IsOn ? "Ngắt kết nối" : "Kết nối";
    public bool NoActivities => Sync.Activities.Count == 0;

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
    private async Task ToggleConnectionAsync()
    {
        if (IsOn) await Sync.DisconnectAsync();
        else Sync.Start();
    }

    [RelayCommand]
    private Task ScanAsync() => Nav.PushAsync(new ScanPage(this));

    /// <summary>Đã từng ghép với PC này thì tiếp tục luôn; PC mới thì chọn folder trước.</summary>
    public async Task OnScannedAsync(PairingOffer offer)
    {
        if (Sync.FindKnown(offer) is null)
        {
            var scan = Top;
            await Nav.PushAsync(new ChooseFolderPage(new ChooseFolderViewModel(offer.PcName, isChange: false, async folder =>
            {
                await Sync.PairAsync(offer, folder);
                await Nav.PopToRootAsync();
            })));
            Nav.RemovePage(scan);
            return;
        }
        await Nav.PopToRootAsync();
        try { await Sync.PairAsync(offer, null); }
        catch (Exception ex) { await Top.DisplayAlertAsync("Không kết nối được", ex.Message, "Đóng"); }
    }

    [RelayCommand]
    private Task ChangeFolderAsync() => Sync.Pc is not { } pc ? Task.CompletedTask
        : Nav.PushAsync(new ChooseFolderPage(new ChooseFolderViewModel(pc.Name, isChange: true, async folder =>
        {
            if (folder == pc.Folder) { await Nav.PopToRootAsync(); return; }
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
        < 1 << 20 => $"{bytes / 1024.0:0} KB",
        < 1L << 30 => $"{bytes / 1048576.0:0.#} MB",
        _ => $"{bytes / 1073741824.0:0.#} GB",
    };
}
