using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Protocol;
using SyncMobile.Core.Security;
using SyncMobile.Core.Sync;
using Xunit;

namespace SyncMobile.Core.Tests;

/// <summary>Ghép đôi, mã hoá, chỉ nhận máy đã ghép — chạy thật qua TCP với PcHost và PhoneLink.</summary>
public sealed class SecureLinkTests : IDisposable
{
    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(30), Wait = TimeSpan.FromSeconds(10);
    private readonly string _root = Directory.CreateTempSubdirectory("syncmobile-link-").FullName;
    private readonly DeviceKey _pcKey = DeviceKey.Create(), _phoneKey = DeviceKey.Create();
    private readonly PairRegistry<PairedPhone> _phones;
    private readonly PcHost _host;
    private readonly InMemoryFileSystem _phone = new();
    private readonly MemoryPairStore _phoneStore = new();
    private readonly BlockingCollection<string> _events = new();

    public SecureLinkTests()
    {
        _phones = NewRegistry();
        _host = new PcHost(_pcKey, "PC", _phones, 0);
        _host.Paired += _ => _events.Add("ghép");
        _host.Connected += _ => _events.Add("nối");
        _host.Disconnected += _ => _events.Add("ngắt");
        _host.Start();
    }

    public void Dispose()
    {
        _host.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private PairRegistry<PairedPhone> NewRegistry() => new(Path.Combine(_root, "phones.json"), p => p.Id);
    private string PcFile(string name) => Path.Combine(_root, "pc", name);
    private PairingOffer Offer(TimeSpan? valid = null) => _host.OpenPairing(Path.Combine(_root, "pc"), ["127.0.0.1"], valid ?? Wait);
    private PhoneLink Link(DeviceKey? key = null) => new(key ?? _phoneKey, "Phone");

    private void Expect(params string[] events)
    {
        foreach (var e in events)
        {
            Assert.True(_events.TryTake(out var got, Wait), $"Chờ '{e}' quá lâu.");
            Assert.Equal(e, got);
        }
    }

    /// <summary>Chạy một phiên cho tới khi <paramref name="until"/> đúng, rồi ngắt sạch.</summary>
    private void Session(PairedPc pc, Func<bool> until, DeviceKey? key = null)
    {
        using var cts = new CancellationTokenSource(Wait);
        bool ok = false;
        Link(key).Run(pc, _phone, _phoneStore, Fast, _ => { if (until()) { ok = true; cts.Cancel(); } }, cts.Token);
        Assert.True(ok);
    }

    [Fact]
    public void F1_pair_then_sync_both_ways_and_remembered_after_restart()
    {
        _phone.Write("a", "ĐT");
        var pc = Link().Pair(Offer(), "folder");
        int round = 0;
        Session(pc, () =>
        {
            if (round++ == 0) File.WriteAllText(PcFile("b"), "PC");
            return _phone.Exists("b");
        });
        Assert.Equal("ĐT", File.ReadAllText(PcFile("a")));
        Assert.Equal("PC", _phone.ReadText("b"));
        Expect("ghép", "nối", "ngắt");

        var saved = Assert.Single(NewRegistry().All);
        Assert.Equal(_phoneKey.Id, saved.Id);
        // Khoá lưu rồi nạp lại vẫn là máy đó.
        Assert.Equal(_phoneKey.Id, DeviceKey.Import(_phoneKey.Export()).Id);
        Session(pc, () => true, DeviceKey.Import(_phoneKey.Export()));
    }

    [Fact]
    public void F1_scanning_again_continues_with_the_same_folders()
    {
        _phone.Write("a", "x");
        var pc = Link().Pair(Offer(), "folder");
        Session(pc, () => true);
        var other = _host.OpenPairing(Path.Combine(_root, "chỗ khác"), ["127.0.0.1"], Wait);
        var again = Link().Pair(other, "bỏ qua", known: pc);
        Assert.Equal((pc.Folder, pc.FolderId), (again.Folder, again.FolderId));
        Assert.Equal(Path.Combine(_root, "pc"), Assert.Single(_phones.All).Folder);
        Session(again, () => true);
    }

    [Fact]
    public void F1_stranger_is_refused()
    {
        _phone.Write("a", "x");
        var pc = Link().Pair(Offer(), "folder");
        using var stranger = DeviceKey.Create();
        Assert.Throws<NotPairedException>(() => Session(pc, () => true, stranger));
        Assert.False(File.Exists(PcFile("a")));
    }

    [Fact]
    public void F1_pairing_code_is_single_use_expires_and_must_match()
    {
        using var other = DeviceKey.Create();
        var offer = Offer();
        Assert.Throws<NotPairedException>(() => Link(other).Pair(offer with { Token = new string('0', 32) }, ""));
        Link().Pair(offer, "");
        Assert.Throws<NotPairedException>(() => Link(other).Pair(offer, ""));
        Assert.Throws<NotPairedException>(() => Link(other).Pair(Offer(TimeSpan.Zero), ""));
        var closed = Offer();
        _host.ClosePairing();
        Assert.Throws<NotPairedException>(() => Link(other).Pair(closed, ""));
        Assert.Single(_phones.All);
    }

    [Fact]
    public void F1_phone_refuses_a_fake_pc()
    {
        using var realPc = DeviceKey.Create();
        Assert.Throws<IOException>(() => Link().Pair(Offer() with { PcId = realPc.Id }, ""));
        Assert.Empty(_phones.All);
    }

    [Fact]
    public void F1_plain_connection_gets_nothing_and_host_survives()
    {
        using (var tcp = TcpConnect.To("127.0.0.1", _host.Port))
        using (var s = tcp.GetStream())
        {
            Frame.Write(s, Op.Manifest, []);
            s.ReadTimeout = 5000;
            var buffer = new byte[4096];
            int n = 0;
            try { n = s.Read(buffer); } catch (IOException) { }
            Assert.True(n < 100); // cùng lắm là một cảnh báo TLS
        }
        Link().Pair(Offer(), "");
        Assert.Single(_phones.All);
    }

    [Fact]
    public async Task F3_nothing_readable_on_the_wire()
    {
        // Đứng giữa đường truyền và ghi lại toàn bộ byte.
        var seen = new MemoryStream();
        var relay = new TcpListener(IPAddress.Loopback, 0);
        relay.Start();
        var relayTask = Task.Run(async () =>
        {
            for (int i = 0; i < 2; i++)
            {
                using var a = await relay.AcceptTcpClientAsync();
                using var b = TcpConnect.To("127.0.0.1", _host.Port);
                await Task.WhenAny(Pump(a, b), Pump(b, a));
                await Task.Delay(50);
            }
        });
        async Task Pump(TcpClient from, TcpClient to)
        {
            var buf = new byte[65536];
            int n;
            while ((n = await from.GetStream().ReadAsync(buf)) > 0)
            {
                lock (seen) seen.Write(buf, 0, n);
                await to.GetStream().WriteAsync(buf.AsMemory(0, n));
            }
        }

        _phone.Write("ten-file-rieng.txt", "NOI-DUNG-RIENG-TU");
        var offer = Offer() with { Port = ((IPEndPoint)relay.LocalEndpoint).Port };
        var pc = Link().Pair(offer, "");
        Session(pc, () => true);
        await relayTask.WaitAsync(Wait);

        Assert.Equal("NOI-DUNG-RIENG-TU", File.ReadAllText(PcFile("ten-file-rieng.txt")));
        var wire = Encoding.Latin1.GetString(seen.ToArray());
        Assert.True(wire.Length > 500);
        foreach (var secret in new[] { "NOI-DUNG-RIENG-TU", "ten-file-rieng", offer.Token }) Assert.DoesNotContain(secret, wire);
    }

    [Fact]
    public async Task D6_unpair_disconnects_refuses_and_keeps_files()
    {
        _phone.Write("a", "x");
        var pc = Link().Pair(Offer(), "");
        using var synced = new ManualResetEventSlim();
        var run = Task.Run(() => Link().Run(pc, _phone, _phoneStore, Fast, _ => synced.Set(), CancellationToken.None));
        Assert.True(synced.Wait(Wait));

        _host.Unpair(_phoneKey.Id);

        await Assert.ThrowsAnyAsync<IOException>(() => run.WaitAsync(Wait));
        Assert.Throws<NotPairedException>(() => Session(pc, () => true));
        Assert.True(_phone.Exists("a"));
        Assert.True(File.Exists(PcFile("a")));
    }

    [Fact]
    public async Task Cancel_during_big_transfer_returns_quickly_and_resumes_later()
    {
        // Đường truyền "nghẽn": trạm giữa nhận kết nối nhưng ngừng chuyển dữ liệu sau 1 MB.
        _phone.Write("to.bin", new byte[60_000_000]);
        var pc = Link().Pair(Offer(), "");
        using var relay = new TcpListener(IPAddress.Loopback, 0);
        relay.Start();
        _ = Task.Run(async () =>
        {
            using var a = await relay.AcceptTcpClientAsync();
            using var b = TcpConnect.To("127.0.0.1", _host.Port);
            _ = b.GetStream().CopyToAsync(a.GetStream());
            var buf = new byte[65536];
            for (int total = 0, n; total < 1_000_000 && (n = await a.GetStream().ReadAsync(buf)) > 0; total += n)
                await b.GetStream().WriteAsync(buf.AsMemory(0, n));
            await Task.Delay(8000);
        });
        using var cts = new CancellationTokenSource(500);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var slow = pc with { Port = ((IPEndPoint)relay.LocalEndpoint).Port };
        await Task.Run(() => Link().Run(slow, _phone, _phoneStore, Fast, _ => { }, cts.Token)).WaitAsync(Wait); // không ném lỗi
        Assert.InRange(clock.Elapsed.TotalSeconds, 0.4, 6);
        Assert.False(File.Exists(PcFile("to.bin")));

        Session(pc, () => true);
        Assert.Equal(60_000_000, new FileInfo(PcFile("to.bin")).Length);
    }

    [Fact]
    public async Task C8_reconnect_replaces_the_stale_session()
    {
        _phone.Write("a", "x");
        var pc = Link().Pair(Offer(), "");
        using var synced = new ManualResetEventSlim();
        var first = Task.Run(() => Link().Run(pc, _phone, _phoneStore, Fast, _ => synced.Set(), CancellationToken.None));
        Assert.True(synced.Wait(Wait));

        Session(pc, () => true);

        await Assert.ThrowsAnyAsync<IOException>(() => first.WaitAsync(Wait));
        Expect("ghép", "nối", "ngắt", "nối", "ngắt"); // không bao giờ có hai phiên cùng lúc
    }
}
