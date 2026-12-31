using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SyncMobile.Core.Protocol;

/// <summary>Bộ lắng nghe TCP cho phía bị động. Dùng cổng 0 để hệ thống tự cấp cổng (đọc qua Port).</summary>
public sealed class TcpSyncListener : IDisposable
{
    private readonly TcpListener _listener;

    public TcpSyncListener(int port) => _listener = new TcpListener(IPAddress.Any, port);

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Start() => _listener.Start();
    public TcpClient Accept() => _listener.AcceptTcpClient();
    public void Dispose() => _listener.Stop();
}

/// <summary>Kết nối TCP tới phía bị động.</summary>
public static class TcpConnect
{
    public static TcpClient To(string host, int port)
    {
        var client = new TcpClient();
        client.Connect(host, port);
        return client;
    }
}

/// <summary>Beacon quảng bá trên LAN để hai máy tìm thấy nhau.</summary>
public sealed record PeerBeacon(string DeviceName, int Port, string Fingerprint);

/// <summary>
/// Khám phá peer trên cùng mạng LAN bằng UDP broadcast. Beacon mang tên thiết bị, cổng TCP đang
/// nghe và vân tay (fingerprint) để nhận diện. Mã hoá/giải mã là thuần nên test được.
/// </summary>
public static class LanDiscovery
{
    public const int DiscoveryPort = 45454;
    private const string Prefix = "SYNCMOBILE1";

    public static byte[] Encode(PeerBeacon beacon)
        => Encoding.UTF8.GetBytes($"{Prefix}|{beacon.DeviceName}|{beacon.Port}|{beacon.Fingerprint}");

    public static PeerBeacon? TryDecode(byte[] data)
    {
        var parts = Encoding.UTF8.GetString(data).Split('|');
        if (parts.Length != 4 || parts[0] != Prefix) return null;
        if (!int.TryParse(parts[2], out var port)) return null;
        return new PeerBeacon(parts[1], port, parts[3]);
    }

    public static void BroadcastOnce(PeerBeacon beacon)
    {
        using var udp = new UdpClient { EnableBroadcast = true };
        var data = Encode(beacon);
        udp.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
    }

    public static PeerBeacon? ListenOnce(int timeoutMs)
    {
        using var udp = new UdpClient(DiscoveryPort) { EnableBroadcast = true };
        udp.Client.ReceiveTimeout = timeoutMs;
        try
        {
            var ep = new IPEndPoint(IPAddress.Any, 0);
            return TryDecode(udp.Receive(ref ep));
        }
        catch (SocketException)
        {
            return null;
        }
    }
}
