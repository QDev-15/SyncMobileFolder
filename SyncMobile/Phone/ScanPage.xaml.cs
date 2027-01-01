using SyncMobile.Controls;
using SyncMobile.Core.Protocol;
using SyncMobile.ViewModels;
using ZXing.Net.Maui;

namespace SyncMobile.Phone;

public partial class ScanPage : ContentPage
{
    private readonly HomeViewModel _home;
    private bool _done;

    public ScanPage(HomeViewModel home)
    {
        InitializeComponent();
        _home = home;
        Camera.Options = new BarcodeReaderOptions { Formats = BarcodeFormat.QrCode, AutoRotate = true, TryHarder = true };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (await Permissions.RequestAsync<Permissions.Camera>() == PermissionStatus.Granted) Camera.IsDetecting = true;
        else Hint.Text = "Chưa có quyền dùng camera. Hãy cấp quyền trong Cài đặt, hoặc dán mã bên dưới.";
    }

    protected override void OnDisappearing()
    {
        Camera.IsDetecting = false;
        base.OnDisappearing();
    }

    private void OnDetected(object? sender, BarcodeDetectionEventArgs e)
    {
        var text = e.Results.FirstOrDefault()?.Value;
        MainThread.BeginInvokeOnMainThread(() => Use(text));
    }

    private async void OnPaste(object? sender, EventArgs e) => Use(await Clipboard.Default.GetTextAsync());

    private async void Use(string? text)
    {
        if (_done) return;
        if (PairingOffer.TryParse(text) is not { } offer)
        {
            Hint.Text = "Đây không phải mã của SyncMobile. Hãy quét mã trong “Thêm điện thoại” trên máy tính.";
            return;
        }
        _done = true;
        Camera.IsDetecting = false;
        ShowFound(offer);
        if (await _home.OnScannedAsync(offer, this)) return;
        Found.IsVisible = false;
        Paste.IsEnabled = true;
        _done = false;
        Camera.IsDetecting = true;
    }

    private void ShowFound(PairingOffer offer)
    {
        FoundText.Text = _home.IsKnown(offer) ? $"Đang kết nối với {offer.PcName}…" : "Đang mở bước chọn folder…";
        Paste.IsEnabled = false;
        (FoundBadge.Glyph, FoundBadge.Look) = (Glyphs.Check, LinkVisual.Off);
        Found.IsVisible = true;
        FoundBadge.Look = LinkVisual.Done;
    }

    private async void OnBack(object? sender, EventArgs e) => await Navigation.PopAsync();
}
