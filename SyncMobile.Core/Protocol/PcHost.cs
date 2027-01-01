using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Models;
using SyncMobile.Core.Security;
using SyncMobile.Core.Sync;

namespace SyncMobile.Core.Protocol;

/// <summary>
/// Phía PC: chờ điện thoại nối tới. Chỉ phục vụ máy đã ghép; máy lạ chỉ làm được đúng một việc là gửi
/// mã ghép đôi đang hiện trên màn hình.
/// </summary>
public sealed class PcHost : IDisposable
{
    private sealed record Active(TcpClient Tcp, TaskCompletionSource Done);

    private readonly DeviceKey _key;
    private readonly PeerInfo _me;
    private readonly PairRegistry<PairedPhone> _phones;
    private readonly TcpSyncListener _listener;
    private readonly Dictionary<string, Active> _active = new();
    private readonly Dictionary<string, FilePairStore> _stores = new();
    private readonly SemaphoreSlim _slots = new(16);
    private volatile PairingTicket? _ticket;
    private volatile bool _stopped;

    public PcHost(DeviceKey key, string name, PairRegistry<PairedPhone> phones, int port)
    {
        _key = key;
        _me = new PeerInfo(name, key.Id, DeviceKind.Pc);
        _phones = phones;
        _listener = new TcpSyncListener(port);
    }

    public int Port => _listener.Port;

    public event Action<PairedPhone>? Paired;
    public event Action<PairedPhone>? Connected;
    /// <summary>Đã ngắt, và những thay đổi chưa kịp gửi đã được ghi sổ (hỏi người dùng qua StoreFor).</summary>
    public event Action<PairedPhone>? Disconnected;

    /// <summary>Đứt giữa chừng (mất Wi-Fi, app điện thoại bị đóng), không phải người dùng bấm ngắt. Luôn đến ngay trước Disconnected.</summary>
    public event Action<PairedPhone>? Lost;

    public event Action<PairedPhone, FileActivity>? Activity;
    public event Action<PairedPhone, SyncProgress>? Progress;

    public void Start()
    {
        _listener.Start();
        new Thread(AcceptLoop) { IsBackground = true, Name = "SyncMobile accept" }.Start();
    }

    /// <summary>Mở một lượt ghép. Nội dung trả về dùng để vẽ mã QR; mã trước đó hết tác dụng.</summary>
    public PairingOffer OpenPairing(string folder, IReadOnlyList<string> hosts, TimeSpan validFor)
    {
        var ticket = new PairingTicket(folder, validFor);
        _ticket = ticket;
        return new PairingOffer(_me.Name, _me.Id, hosts, Port, ticket.Token);
    }

    public void ClosePairing() => _ticket = null;

    /// <summary>Trạng thái cặp ghép; UI và phiên đồng bộ dùng chung một đối tượng.</summary>
    public PairStore StoreFor(PairedPhone phone)
    {
        lock (_stores)
            return _stores.TryGetValue(phone.Id, out var s) ? s : _stores[phone.Id] = new FilePairStore(phone.Folder, phone.Id);
    }

    /// <summary>Gỡ ghép: ngắt ngay và không nhận lại. Không đụng tới file ở bên nào.</summary>
    public void Unpair(string phoneId)
    {
        _phones.Remove(phoneId);
        CloseActive(phoneId);
        lock (_stores) _stores.Remove(phoneId);
    }

    private void AcceptLoop()
    {
        while (!_stopped)
        {
            TcpClient tcp;
            try { tcp = _listener.Accept(); }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                if (_stopped) return;
                Thread.Sleep(200);
                continue;
            }
            if (!_slots.Wait(0)) { tcp.Dispose(); continue; }
            Task.Factory.StartNew(() =>
            {
                try { Handle(tcp); }
                catch (Exception ex) when (ex is IOException or AuthenticationException or SocketException or ObjectDisposedException or InvalidOperationException)
                {
                    // Máy lạ, kết nối hỏng…: bỏ kết nối này, vẫn tiếp tục chờ máy khác.
                }
                finally { tcp.Dispose(); _slots.Release(); }
            }, TaskCreationOptions.LongRunning);
        }
    }

    private void Handle(TcpClient tcp)
    {
        var (ssl, peerId) = SecureChannel.AsServer(tcp, _key);
        using var _ = ssl;

        // Lệnh đầu tiên cho biết máy này muốn ghép hay muốn đồng bộ. Giới hạn cỡ: máy lạ không được bắt PC cấp bộ nhớ lớn.
        var first = Frame.Read(ssl, maxPayload: 4096);
        var phone = _phones.Get(peerId);
        if (first.Op == Op.Pair)
        {
            var known = phone is not null;
            phone = TryPair(peerId, first.Payload, phone);
            if (phone is not null) Paired?.Invoke(phone);
            Frame.Write(ssl, phone is null ? Op.NotPaired : Op.Ok, [known ? (byte)1 : (byte)0]);
            return;
        }
        if (phone is null) { Frame.Write(ssl, Op.NotPaired, []); return; }

        SecureChannel.AllowIdle(ssl);
        var mine = new Active(tcp, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        Active? old;
        while (true)
        {
            lock (_active)
            {
                if (!_active.TryGetValue(peerId, out old)) { _active[peerId] = mine; break; }
            }
            // Điện thoại nối lại trong khi phiên cũ chưa biết mình đã chết: đóng phiên cũ, chờ ghi sổ xong.
            old.Tcp.Dispose();
            old.Done.Task.Wait();
        }

        bool clean = false;
        try
        {
            if (_phones.Get(peerId) is null) return; // vừa bị gỡ ghép
            Connected?.Invoke(phone);
            clean = new SyncServer(new PhysicalFileSystem(phone.Folder), _me, _ => StoreFor(phone),
                a => Activity?.Invoke(phone, a), p => Progress?.Invoke(phone, p)).Serve(ssl, peerId, first);
        }
        finally
        {
            // Báo "đã ngắt" TRƯỚC khi nhường chỗ, để không đến sau "đã nối" của phiên kế tiếp.
            try
            {
                if (!clean) Lost?.Invoke(phone);
                Disconnected?.Invoke(phone);
            }
            finally
            {
                lock (_active) _active.Remove(peerId);
                mine.Done.SetResult();
            }
        }
    }

    private PairedPhone? TryPair(string peerId, byte[] payload, PairedPhone? known)
    {
        var r = new PayloadReader(payload);
        var token = r.String();
        var name = r.String();
        var ticket = _ticket;
        if (ticket is null || !ticket.TryUse(token)) return null;
        _ticket = null;
        // Đã từng ghép: tiếp tục với folder cũ trên PC, bỏ qua folder vừa chọn.
        var phone = known is not null ? known with { Name = name }
            : new PairedPhone(peerId, name, PcFolder.Prepare(ticket.Folder, name, peerId));
        _phones.Set(phone);
        return phone;
    }

    private void CloseActive(string id)
    {
        Active? a;
        lock (_active) _active.TryGetValue(id, out a);
        a?.Tcp.Dispose();
    }

    public void Dispose()
    {
        _stopped = true;
        _listener.Dispose();
        Active[] all;
        lock (_active) all = _active.Values.ToArray();
        foreach (var a in all) a.Tcp.Dispose();
        Task.WaitAll(all.Select(a => a.Done.Task).ToArray(), TimeSpan.FromSeconds(5)); // chờ ghi sổ xong
    }
}
