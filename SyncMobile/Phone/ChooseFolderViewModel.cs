using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncMobile.Controls;
using SyncMobile.Storage;
using AUri = Android.Net.Uri;

namespace SyncMobile.Phone;

/// <summary>Chọn đúng MỘT folder: folder có sẵn, hoặc tạo folder mới. Chưa tạo/đổi gì cho tới khi bấm nút cuối.</summary>
public partial class ChooseFolderViewModel(string pcName, bool isChange, Func<string, Task> onConfirm) : ObservableObject
{
    private AUri? _picked;

    public string Title => isChange ? "Đổi folder" : "Chọn folder";
    public string Subtitle => isChange ? $"Chọn folder khác để đồng bộ với {pcName}" : $"Lần đầu kết nối với {pcName}. Chọn một folder để đồng bộ.";
    public string ConfirmText => isChange ? "Đổi sang folder này" : "Kết nối";
    public string NewFolderName { get; } = $"{SafeName(pcName)}_{DateTime.Now:yyyy-MM-dd}";
    public string NewFolderHint => $"Tạo folder “{NewFolderName}” ở nơi bạn chọn";

    public string Info => isChange
        ? "File cũ trên PC sẽ vào thùng rác 30 ngày. File trên điện thoại giữ nguyên."
        : "Mỗi máy tính chỉ đồng bộ với một folder. Có thể đổi folder sau.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExistingStroke), nameof(NewStroke), nameof(ExistingFill), nameof(NewFill))]
    public partial bool IsNew { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChosen), nameof(ExistingStroke), nameof(NewStroke), nameof(ExistingFill), nameof(NewFill))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial string Chosen { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; set; } = "";

    public bool HasChosen => Chosen.Length > 0;
    public bool HasError => Error.Length > 0;
    private static Color Stroke(bool on) => Color.FromArgb(on ? "#2563eb" : "#e2e8f0");
    private static Color Fill(bool on) => Color.FromArgb(on ? "#eff6ff" : "#ffffff");
    public Color ExistingStroke => Stroke(HasChosen && !IsNew);
    public Color NewStroke => Stroke(HasChosen && IsNew);
    public Color ExistingFill => Fill(HasChosen && !IsNew);
    public Color NewFill => Fill(HasChosen && IsNew);

    /// <summary>Đang tạo folder, ghép đôi: hiện các bước và khoá lựa chọn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(ShowSteps))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FolderStep), nameof(PairStep))]
    public partial bool FolderReady { get; set; }

    public bool CanEdit => !IsBusy;
    public bool ShowSteps => IsBusy && !isChange;
    public string BusyText => isChange ? "Đang đổi folder…" : "Đang kết nối…";
    public string PairText => $"Ghép với {pcName}";
    public LinkVisual FolderStep => FolderReady ? LinkVisual.Done : LinkVisual.Busy;
    public LinkVisual PairStep => FolderReady ? LinkVisual.Busy : LinkVisual.Off;

    [RelayCommand] private Task PickExistingAsync() => PickAsync(false);
    [RelayCommand] private Task PickNewAsync() => PickAsync(true);

    private async Task PickAsync(bool isNew)
    {
        if (IsBusy) return;
        Error = "";
        if (await FolderPicker.PickAsync() is not { } uri) return; // người dùng bấm quay lại
        _picked = uri;
        IsNew = isNew;
        Chosen = FolderPicker.Describe(uri.ToString()!) + (isNew ? "/" + NewFolderName : "");
    }

    [RelayCommand(CanExecute = nameof(HasChosen))]
    private async Task ConfirmAsync()
    {
        try
        {
            Error = "";
            FolderReady = false;
            IsBusy = true;
            await Task.Yield(); // cho giao diện kịp vẽ trước khi tạo folder
            if (IsNew)
            {
                _picked = FolderPicker.CreateChild(_picked!, NewFolderName);
                Chosen = FolderPicker.Describe(_picked.ToString()!);
                IsNew = false; // bấm lại (sau khi lỗi mạng) thì dùng folder vừa tạo, không tạo thêm
            }
            FolderReady = true;
            await onConfirm(_picked!.ToString()!);
        }
        catch (Exception ex) { Error = ViewModels.SyncText.Error(ex); }
        finally { IsBusy = false; }
    }

    private static string SafeName(string name)
    {
        var safe = string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' ? c : '-')).Trim();
        return safe.Length == 0 ? "PC" : safe;
    }
}
