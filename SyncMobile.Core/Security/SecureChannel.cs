using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace SyncMobile.Core.Security;

/// <summary>
/// Kênh TLS hai chiều: cả hai bên đều phải chứng minh có khoá riêng. Không dùng CA; tin hay không là
/// so vân tay: điện thoại đã biết vân tay PC từ mã QR, PC so với danh sách điện thoại đã ghép.
/// </summary>
public static class SecureChannel
{
    private const int HandshakeTimeoutMs = 10_000;

    public static SslStream AsClient(TcpClient tcp, DeviceKey me, string expectedPeerId)
    {
        var ssl = Prepare(tcp);
        Authenticate(ssl, () => ssl.AuthenticateAsClient(new SslClientAuthenticationOptions
        {
            TargetHost = "syncmobile",
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            ClientCertificates = new X509CertificateCollection { me.Certificate },
            LocalCertificateSelectionCallback = (_, _, _, _, _) => me.Certificate,
            RemoteCertificateValidationCallback = (_, cert, _, _) => cert is not null && DeviceKey.IdOf(cert) == expectedPeerId,
        }));
        return ssl;
    }

    /// <summary>PeerId là vân tay đã được TLS xác minh; bên gọi phải tự quyết có cho vào hay không.</summary>
    public static (SslStream Stream, string PeerId) AsServer(TcpClient tcp, DeviceKey me)
    {
        var ssl = Prepare(tcp);
        Authenticate(ssl, () => ssl.AuthenticateAsServer(new SslServerAuthenticationOptions
        {
            ServerCertificate = me.Certificate,
            ClientCertificateRequired = true,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            RemoteCertificateValidationCallback = (_, cert, _, _) => cert is not null,
        }));
        if (ssl.RemoteCertificate is null || !ssl.IsMutuallyAuthenticated)
        {
            ssl.Dispose();
            throw new AuthenticationException("Thiết bị kia không có chứng chỉ.");
        }
        return (ssl, DeviceKey.IdOf(ssl.RemoteCertificate));
    }

    private static SslStream Prepare(TcpClient tcp)
    {
        tcp.NoDelay = true;
        // Rút Wi-Fi không gửi tín hiệu gì; nhờ keep-alive mà mất kết nối được phát hiện sau ~30 giây.
        tcp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        tcp.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 15);
        tcp.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
        tcp.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        var net = tcp.GetStream();
        net.ReadTimeout = net.WriteTimeout = HandshakeTimeoutMs; // máy lạ không giữ chỗ được mãi
        return new SslStream(net);
    }

    private static void Authenticate(SslStream ssl, Action handshake)
    {
        try { handshake(); }
        catch { ssl.Dispose(); throw; }
    }

    /// <summary>Gọi sau khi đã xác nhận đúng máy: phiên đồng bộ được phép im lặng lâu (quét folder lớn).</summary>
    public static void AllowIdle(SslStream ssl) => ssl.ReadTimeout = ssl.WriteTimeout = Timeout.Infinite;
}
