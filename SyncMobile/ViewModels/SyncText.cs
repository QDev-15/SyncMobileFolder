using System.Globalization;
using System.Net.Sockets;
using System.Security.Authentication;
using SyncMobile.Core.Sync;

namespace SyncMobile.ViewModels;

/// <summary>Lời báo tiến độ: hai máy nói cùng một việc, mỗi máy theo góc nhìn của mình.</summary>
public static class SyncText
{
    /// <summary>Giao diện là tiếng Việt nên số luôn viết kiểu Việt (1.501), không theo ngôn ngữ của máy.</summary>
    public static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    public static string Count(int n) => n.ToString("N0", Vietnamese);

    private static bool Sending(SyncProgress p, bool onPhone) => p.ToPc == onPhone;

    public static string Verb(SyncProgress p, bool onPhone) => !p.Copying ? "Đang cập nhật" : Sending(p, onPhone) ? "Đang gửi" : "Đang nhận";

    public static string Title(SyncProgress p, bool onPhone)
    {
        var other = onPhone ? "máy tính" : "điện thoại";
        return (p.Copying, Sending(p, onPhone)) switch
        {
            (true, true) => $"Đang gửi sang {other}",
            (true, false) => $"Đang nhận từ {other}",
            (false, true) => $"Đang cập nhật {other}",
            _ => $"Đang cập nhật theo {other}",
        };
    }

    /// <summary>Lỗi mạng của .NET là chữ kỹ thuật (trên Android chỉ còn mã như net_io_eof): đổi thành lời người dùng hiểu.</summary>
    public static string Error(Exception ex) =>
        ex is System.IO.EndOfStreamException or SocketException or ObjectDisposedException or AuthenticationException
        || ex.InnerException is SocketException or ObjectDisposedException || ex.Message.StartsWith("net_", StringComparison.Ordinal)
            ? "Không liên lạc được với máy tính. Hãy kiểm tra hai máy cùng Wi-Fi và SyncMobile trên máy tính đang mở."
            : ex.Message;

    public static double Fraction(SyncProgress p) => p.Total > 0 ? Math.Clamp((double)p.Done / p.Total, 0, 1) : 0;
    public static string Percent(SyncProgress p) => $"{Math.Floor(Fraction(p) * 100):0}%";
}
