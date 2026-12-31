using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncMobile.Services;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace SyncMobile.ViewModels;

/// <summary>Hộp "Thêm điện thoại" (mockup AddDevice): chọn folder trên PC rồi hiện mã QR.</summary>
public partial class PairingViewModel(PcSyncService service) : ObservableObject
{
    private string _code = "";
    private int _version;

    [ObservableProperty] public partial bool IsOpen { get; set; }
    [ObservableProperty] public partial string Folder { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial IDrawable? Qr { get; set; }

    public void Open()
    {
        if (service.Host is null) return;
        if (Folder.Length == 0)
            Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "SyncMobile");
        IsOpen = true;
        Renew();
    }

    [RelayCommand]
    public void Close()
    {
        _version++;
        IsOpen = false;
        service.Host?.ClosePairing();
    }

    private async void Renew()
    {
        var version = ++_version;
        _code = service.OpenPairing(Folder).ToString();
        Qr = new QrDrawable(_code);
        Status = $"Máy tính này: {service.PcName} · chờ điện thoại quét mã…";
        await Task.Delay(PcSyncService.PairingValidFor - TimeSpan.FromSeconds(15));
        if (version == _version) Renew(); // mã sắp hết hạn: thay mã mới khi hộp còn mở
    }

    [RelayCommand]
    private async Task PickFolderAsync()
    {
        var picker = new Windows.Storage.Pickers.FolderPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        var window = (MauiWinUIWindow)Application.Current!.Windows[0].Handler!.PlatformView!;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, window.WindowHandle);
        if (await picker.PickSingleFolderAsync() is not { } folder) return;
        Folder = folder.Path;
        if (IsOpen) Renew();
    }

    [RelayCommand]
    private async Task CopyCodeAsync()
    {
        await Clipboard.Default.SetTextAsync(_code);
        Status = "Đã sao chép mã. Mã chỉ dùng được một lần.";
    }
}

/// <summary>Vẽ mã QR nét ở mọi mức phóng to màn hình.</summary>
public sealed class QrDrawable(string text) : IDrawable
{
    private readonly BitMatrix _bits = new QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, 0, 0,
        new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 0, [EncodeHintType.CHARACTER_SET] = "UTF-8" });

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.FillColor = Colors.White;
        canvas.FillRectangle(area);
        canvas.FillColor = Color.FromArgb("#0f172a");
        canvas.Antialias = false;
        var cell = Math.Min(area.Width, area.Height) / _bits.Width;
        for (int y = 0; y < _bits.Height; y++)
            for (int x = 0; x < _bits.Width; x++)
            {
                if (!_bits[x, y]) continue;
                int run = 1;
                while (x + run < _bits.Width && _bits[x + run, y]) run++;
                canvas.FillRectangle(area.X + x * cell, area.Y + y * cell, run * cell + 0.3f, cell + 0.3f);
                x += run - 1;
            }
    }
}
