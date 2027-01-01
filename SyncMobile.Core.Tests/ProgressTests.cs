using System.Collections.Concurrent;
using System.Net.Sockets;
using SyncMobile.Core.Abstractions;
using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Models;
using SyncMobile.Core.Protocol;
using SyncMobile.Core.Security;
using SyncMobile.Core.Sync;
using Xunit;

namespace SyncMobile.Core.Tests;

/// <summary>Báo tiến độ cho giao diện hai máy.</summary>
public sealed class ProgressTests : IDisposable
{
    private static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(30), Wait = TimeSpan.FromSeconds(10);
    private readonly string _root = Directory.CreateTempSubdirectory("syncmobile-progress-").FullName;
    private readonly InMemoryFileSystem _phone = new(), _pc = new();
    private readonly List<SyncProgress> _seen = [];

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private SyncSession Session() => new(
        new LocalEndpoint(_phone, new PeerInfo("Phone", "ph", DeviceKind.Mobile), new MemoryPairStore()),
        new LocalEndpoint(_pc, new PeerInfo("PC", "pc", DeviceKind.Pc), new MemoryPairStore()), "f", _seen.Add);

    [Fact]
    public void P1_counts_every_file_then_done()
    {
        for (int i = 0; i < 3; i++) _phone.Write($"{i}.txt", $"{i}");
        Session().Connect();
        Assert.Equal([(0, 3), (1, 3), (2, 3)], _seen.Where(p => p.Phase == SyncPhase.Syncing).Select(p => (p.Done, p.Total)));
        Assert.All(_seen.SkipLast(1), p => Assert.True(p is { ToPc: true, Copying: true, Size: 1 } && p.Path.EndsWith(".txt")));
        Assert.Equal(new SyncProgress(SyncPhase.Done, 3, 3), _seen[^1]);
    }

    [Fact]
    public void P1_nothing_to_copy_still_ends_with_done()
    {
        Session().Connect();
        Assert.Equal(SyncPhase.Done, Assert.Single(_seen).Phase);
    }

    [Fact]
    public void P2_live_rounds_are_silent_until_something_changes()
    {
        _phone.Write("a", "x");
        var s = Session();
        s.Connect();
        _seen.Clear();
        s.SyncOnce();
        s.SyncOnce();
        Assert.Empty(_seen);

        _pc.Write("b", "từ PC");
        s.SyncOnce();
        Assert.Equal([SyncPhase.Syncing, SyncPhase.Done], _seen.Select(p => p.Phase));
        Assert.False(_seen[0].ToPc);

        _seen.Clear();
        _phone.Delete("a");
        s.SyncOnce();
        Assert.True(_seen[0] is { ToPc: true, Copying: false, Path: "a" });
    }

    [Fact]
    public void P3_file_that_keeps_failing_is_reported_once_not_every_round()
    {
        var pcRoot = Path.Combine(_root, "pc");
        _phone.Write("12:30.jpg", "tên Windows cấm");
        var s = new SyncSession(
            new LocalEndpoint(_phone, new PeerInfo("Phone", "ph", DeviceKind.Mobile), new MemoryPairStore()),
            new LocalEndpoint(new PhysicalFileSystem(pcRoot), new PeerInfo("PC", "pc", DeviceKind.Pc), new MemoryPairStore()), "f", _seen.Add);
        if (s.Connect().Skipped.Count == 0) return; // hệ điều hành này nhận tên đó
        _seen.Clear();
        Assert.Single(s.SyncOnce().Skipped);
        Assert.Empty(_seen);

        _phone.Write("mới.jpg", "x");
        s.SyncOnce();
        Assert.Equal(SyncPhase.Done, _seen[^1].Phase);
    }

    [Fact]
    public void P4_phone_and_pc_see_the_same_numbers_and_scan_is_reported()
    {
        using DeviceKey pcKey = DeviceKey.Create(), phoneKey = DeviceKey.Create();
        using var host = new PcHost(pcKey, "PC", new PairRegistry<PairedPhone>(Path.Combine(_root, "phones.json"), p => p.Id), 0);
        var onPc = new ConcurrentQueue<SyncProgress>();
        int lost = 0;
        using var gone = new ManualResetEventSlim();
        host.Progress += (_, p) => onPc.Enqueue(p);
        host.Lost += _ => lost++;
        host.Disconnected += _ => gone.Set();
        host.Start();
        for (int i = 0; i < 4; i++) _phone.Write($"{i}", "x");

        var link = new PhoneLink(phoneKey, "Phone");
        var pc = link.Pair(host.OpenPairing(Path.Combine(_root, "pc"), ["127.0.0.1"], Wait), "folder");
        using var cts = new CancellationTokenSource(Wait);
        link.Run(pc, _phone, new MemoryPairStore(), Fast, _ => cts.Cancel(), cts.Token, _seen.Add);

        Assert.Contains(_seen, p => p is { Phase: SyncPhase.Scanning, Done: 3 });
        Assert.True(onPc.TryPeek(out var first));
        Assert.Equal((SyncPhase.Syncing, 0, 4), (first.Phase, first.Done, first.Total));
        Assert.Equal((SyncPhase.Done, 4), (onPc.Last().Phase, onPc.Last().Total));
        Assert.True(gone.Wait(Wait));
        Assert.Equal(0, lost); // ngắt chủ động không phải mất kết nối
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task P5_server_tells_goodbye_from_lost_connection_and_infers_done_for_old_phones(bool bye)
    {
        _phone.Write("a", "x");
        var onPc = new ConcurrentQueue<SyncProgress>();
        using var listener = new TcpSyncListener(0);
        listener.Start();
        var server = Task.Run(() =>
        {
            using var conn = listener.Accept();
            using var ns = conn.GetStream();
            return new SyncServer(_pc, new PeerInfo("PC", "pc", DeviceKind.Pc), _ => new MemoryPairStore(), null, onPc.Enqueue).Serve(ns, "ph");
        });
        using (var tcp = TcpConnect.To("127.0.0.1", listener.Port))
        using (var stream = tcp.GetStream())
        {
            var client = new SyncClient(stream);
            NetworkSync.Start(_phone, new PeerInfo("Phone", "ph", DeviceKind.Mobile), client, "pc", new MemoryPairStore(), "f").Session.Connect();
            if (bye) client.Bye();
        }
        Assert.Equal(bye, await server.WaitAsync(Wait));
        Assert.Equal(SyncPhase.Done, Assert.Single(onPc).Phase);
    }

    [Fact]
    public async Task P6_old_pc_that_does_not_know_progress_is_asked_only_once()
    {
        using var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int asked = 0;
        var server = Task.Run(() =>
        {
            using var conn = listener.AcceptTcpClient();
            using var ns = conn.GetStream();
            try { while (true) { Frame.Read(ns); asked++; Frame.Write(ns, Op.Err, "Lệnh không hỗ trợ."u8); } }
            catch (IOException) { }
        });
        using (var tcp = TcpConnect.To("127.0.0.1", ((System.Net.IPEndPoint)listener.LocalEndpoint).Port))
        using (var stream = tcp.GetStream())
        {
            var client = new SyncClient(stream);
            client.Report(new SyncProgress(SyncPhase.Syncing, 0, 2));
            client.Report(new SyncProgress(SyncPhase.Done, 2, 2));
        }
        await server.WaitAsync(Wait);
        Assert.Equal(1, asked);
    }

    [Fact]
    public void P7_cancel_while_connecting_returns_without_error()
    {
        using var key = DeviceKey.Create();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        new PhoneLink(key, "Phone").Run(new PairedPc("x", "PC", ["127.0.0.1"], 9, "", "f"), _phone, new MemoryPairStore(), Fast, _ => { }, cts.Token, _seen.Add);
        Assert.Empty(_seen);
    }

    /// <summary>Folder điện thoại chậm: mỗi thao tác được chọn dừng lại một lúc.</summary>
    private sealed class SlowPhone(IFileSystem inner) : IFileSystem
    {
        public Action OnList = () => { }, OnRead = () => { };
        public IReadOnlyList<string> ListFiles() { OnList(); return inner.ListFiles(); }
        public Stream OpenRead(string path) { OnRead(); return inner.OpenRead(path); }
        public bool Exists(string path) => inner.Exists(path);
        public FileStat Stat(string path) => inner.Stat(path);
        public void EnsureRoot() => inner.EnsureRoot();
        public void Write(string path, Stream content, FileStat? expected) => inner.Write(path, content, expected);
        public void Delete(string path, FileStat expected) => inner.Delete(path, expected);
        public void Move(string from, string to, FileStat expected) => inner.Move(from, to, expected);
        public void PurgeTrash(TimeSpan olderThan) => inner.PurgeTrash(olderThan);
    }

    [Theory]
    [InlineData(true)]  // đang quét folder lớn, không gửi gì
    [InlineData(false)] // đang chép dở nhiều tệp
    public void P9_stopping_in_the_middle_is_a_goodbye_not_a_lost_connection(bool whileScanning)
    {
        const int files = 200;
        using DeviceKey pcKey = DeviceKey.Create(), phoneKey = DeviceKey.Create();
        using var host = new PcHost(pcKey, "PC", new PairRegistry<PairedPhone>(Path.Combine(_root, "phones.json"), p => p.Id), 0);
        int lost = 0;
        using var gone = new SemaphoreSlim(0);
        host.Lost += _ => lost++;
        host.Disconnected += _ => gone.Release();
        host.Start();
        for (int i = 0; i < files; i++) _phone.Write($"{i}", $"nội dung {i}");

        var folder = Path.Combine(_root, "pc");
        var link = new PhoneLink(phoneKey, "Phone");
        var pc = link.Pair(host.OpenPairing(folder, ["127.0.0.1"], Wait), "folder");
        var store = new MemoryPairStore();
        var slow = new SlowPhone(_phone);
        using (var cts = new CancellationTokenSource())
        {
            int lists = 0;
            if (whileScanning) slow.OnList = () => { if (++lists == 2) { cts.Cancel(); Thread.Sleep(3000); } };
            link.Run(pc, slow, store, Fast, _ => { }, cts.Token, p =>
            {
                if (whileScanning || p.Phase != SyncPhase.Syncing) return;
                slow.OnRead = () => Thread.Sleep(50);
                cts.Cancel();
            });
        }
        Assert.True(gone.Wait(Wait));
        Assert.Equal(0, lost);
        int Copied() => Directory.GetFiles(folder).Length;
        if (whileScanning) Assert.Equal(files, Copied());
        else Assert.InRange(Copied(), 1, files - 1);

        // Nối lại thì chép nốt, không mất và không sinh thêm tệp nào.
        slow.OnList = slow.OnRead = () => { };
        using var again = new CancellationTokenSource(Wait);
        link.Run(pc, slow, store, Fast, _ => again.Cancel(), again.Token);
        Assert.Equal(files, Copied());
        Assert.Equal(files, _phone.ListFiles().Count());
        for (int i = 0; i < files; i++) Assert.Equal($"nội dung {i}", File.ReadAllText(Path.Combine(folder, $"{i}")));
    }
}
