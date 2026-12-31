using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Models;
using SyncMobile.Core.Security;
using SyncMobile.Core.Sync;

namespace SyncMobile.Core.Protocol;

/// <summary>PC không nhận máy này: mã ghép sai/hết hạn, hoặc đã bị gỡ ghép.</summary>
public sealed class NotPairedException() : Exception("PC chưa ghép với máy này, hoặc mã đã hết hạn. Hãy quét mã mới.");

/// <summary>Phía điện thoại: ghép với PC và giữ kết nối đồng bộ.</summary>
public sealed class PhoneLink(DeviceKey key, string name)
{
    private const int ConnectTimeoutMs = 4000;
    private static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gửi mã vừa quét. Thành công thì PC đã nhớ điện thoại này. known: bản ghi cũ nếu từng ghép với PC
    /// (giữ nguyên folder), ngược lại dùng folder vừa chọn.
    /// </summary>
    public PairedPc Pair(PairingOffer offer, string phoneFolder, PairedPc? known = null)
    {
        var (ssl, host) = Open(offer.Hosts, offer.Port, offer.PcId);
        using (ssl)
        {
            Frame.Write(ssl, Op.Pair, new PayloadWriter().String(offer.Token).String(name).ToArray());
            var (op, _) = Frame.Read(ssl);
            if (op != Op.Ok) throw new NotPairedException();
        }
        // Địa chỉ vừa nối được đưa lên đầu, lần sau thử trước.
        var hosts = offer.Hosts.OrderBy(h => h != host).ToArray();
        return known is not null ? known with { Name = offer.PcName, Hosts = hosts, Port = offer.Port }
            : new PairedPc(offer.PcId, offer.PcName, hosts, offer.Port, phoneFolder, Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    /// Nối, đồng bộ sang PC, rồi giữ kết nối và đồng bộ hai chiều cho tới khi huỷ. Mất kết nối thì ném
    /// IOException; bên gọi tự quyết khi nào nối lại. Huỷ giữa lúc đang gửi tệp lớn thì chỉ chờ 2 giây rồi
    /// cắt ngang: tệp dở nằm ở tệp tạm, lần nối sau gửi lại.
    /// </summary>
    public void Run(PairedPc pc, IFileSystem fs, PairStore store, TimeSpan interval, Action<SyncResult> onResult, CancellationToken ct)
    {
        var (ssl, _) = Open(pc.Hosts, pc.Port, pc.Id);
        using var cut = new CancellationTokenSource();
        using var onCancel = ct.Register(() => cut.CancelAfter(CloseGrace));
        using var onCut = cut.Token.Register(ssl.Dispose);
        using (ssl)
        try
        {
            SecureChannel.AllowIdle(ssl);
            var client = new SyncClient(ssl);
            var (session, _) = NetworkSync.Start(fs, new PeerInfo(name, key.Id, DeviceKind.Mobile), client, pc.Id, store, pc.FolderId);
            onResult(session.Connect());
            while (!ct.WaitHandle.WaitOne(interval)) onResult(session.SyncOnce());
            session.Close();
            client.Bye();
        }
        catch (Exception ex) when (ct.IsCancellationRequested && ex is IOException or ObjectDisposedException)
        {
            // Người dùng chủ động ngắt: không phải lỗi.
        }
    }

    private (SslStream Stream, string Host) Open(IReadOnlyList<string> hosts, int port, string pcId)
    {
        Exception? last = null;
        foreach (var host in hosts)
        {
            var tcp = new TcpClient();
            try
            {
                using var timeout = new CancellationTokenSource(ConnectTimeoutMs);
                tcp.ConnectAsync(host, port, timeout.Token).AsTask().GetAwaiter().GetResult();
                return (SecureChannel.AsClient(tcp, key, pcId), host);
            }
            catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException or OperationCanceledException)
            {
                tcp.Dispose();
                last = ex;
            }
        }
        throw new IOException("Không nối được tới PC. Hãy kiểm tra hai máy cùng Wi-Fi và app trên PC đang mở.", last);
    }
}
