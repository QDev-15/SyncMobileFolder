using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using SyncMobile.Core.Protocol;

namespace SyncMobile.Services;

/// <summary>Phía PC: chờ điện thoại nối tới suốt thời gian app mở.</summary>
public sealed class PcSyncService(DeviceIdentity identity) : IDisposable
{
    private const int DefaultPort = 45500;
    public static readonly TimeSpan PairingValidFor = TimeSpan.FromMinutes(10);

    public PairRegistry<PairedPhone> Phones { get; } = new(Path.Combine(FileSystem.AppDataDirectory, "phones.json"), p => p.Id);
    public PcHost? Host { get; private set; }
    public string PcName => identity.DeviceName;

    /// <summary>wire: gắn sự kiện trước khi bắt đầu nhận kết nối.</summary>
    public async Task StartAsync(Action<PcHost> wire)
    {
        var key = await identity.GetKeyAsync();
        var host = new PcHost(key, PcName, Phones, DefaultPort);
        wire(host);
        // Không tự đổi sang cổng khác khi bận: điện thoại đã ghép chỉ biết cổng này.
        host.Start();
        Host = host;
    }

    public PairingOffer OpenPairing(string folder) => Host!.OpenPairing(folder, LocalAddresses(), PairingValidFor);

    /// <summary>Mọi địa chỉ IPv4 của máy; mạng có đường ra Internet (thường là Wi-Fi) đứng trước.</summary>
    private static string[] LocalAddresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(n => n.GetIPProperties())
        .OrderByDescending(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
        .SelectMany(p => p.UnicastAddresses)
        .Select(a => a.Address)
        .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.ToString().StartsWith("169.254."))
        .Select(a => a.ToString()).Distinct().Take(4).ToArray();

    public void Dispose() => Host?.Dispose();
}
