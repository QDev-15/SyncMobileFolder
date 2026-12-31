using System.Net.Sockets;
using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Models;
using SyncMobile.Core.Protocol;
using SyncMobile.Core.Sync;
using Xunit;
using static SyncMobile.Core.Tests.TestHelpers;

namespace SyncMobile.Core.Tests;

/// <summary>Phiên đồng bộ thật qua TCP (loopback): PC phục vụ, điện thoại chủ động nối vào.</summary>
public class NetworkSyncTests
{
    private static readonly PeerInfo Phone = new("Phone", "ph", DeviceKind.Mobile), Pc = new("PC", "pc", DeviceKind.Pc);
    private readonly InMemoryFileSystem _phone = new(), _pc = new();
    private readonly MemoryPairStore _phoneStore = new(), _pcStore = new();

    /// <summary>Chạy một phiên; bye = false giả lập mất mạng (đóng socket ngang).</summary>
    private async Task Run(Action<SyncSession, SyncClient> body, bool bye = true)
    {
        using var listener = new TcpSyncListener(0);
        listener.Start();
        var server = Task.Run(() =>
        {
            using var conn = listener.Accept();
            using var ns = conn.GetStream();
            new SyncServer(_pc, Pc, _ => _pcStore).Serve(ns, "ph");
        });
        using (var tcp = TcpConnect.To("127.0.0.1", listener.Port))
        using (var stream = tcp.GetStream())
        {
            var client = new SyncClient(stream);
            var (session, _) = NetworkSync.Start(_phone, Phone, client, "pc", _phoneStore, "f");
            body(session, client);
            if (bye) { session.Close(); client.Bye(); }
        }
        await server.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Full_session_over_tcp_converges()
    {
        _phone.Write("ảnh/1.jpg", "dữ liệu ảnh");
        await Run((s, _) =>
        {
            s.Connect();
            Assert.Equal("dữ liệu ảnh", _pc.ReadText("ảnh/1.jpg"));

            _pc.Write("từ-pc.txt", "PC");
            _pc.Write("ảnh/1.jpg", "PC sửa");
            _phone.Write("ảnh/1.jpg", "ĐT sửa");
            var c = Assert.Single(s.SyncOnce().Plan.Conflicts);

            AssertConverged(_phone, _pc);
            Assert.Equal("ĐT sửa", _pc.ReadText("ảnh/1.jpg"));
            Assert.Equal("PC sửa", _phone.ReadText(c.ConflictPath));
            Assert.Equal("PC", _phone.ReadText("từ-pc.txt"));

            _pc.Delete("từ-pc.txt");
            s.SyncOnce();
            Assert.False(_phone.Exists("từ-pc.txt"));
        });
        Assert.False(_pcStore.LoadJournal().SessionOpen);
        Assert.Empty(_pcStore.LoadJournal().Pending);
    }

    [Fact]
    public async Task N4_connection_drop_over_tcp_records_unsent_changes()
    {
        _phone.Write("a", "gốc");
        await Run((s, _) => { s.Connect(); _pc.Write("a", "PC sửa"); }, bye: false);

        var journal = _pcStore.LoadJournal();
        Assert.False(journal.SessionOpen);
        Assert.Equal(["a"], journal.Pending.Keys);

        await Run((s, _) => Assert.Equal(["a"], s.Connect().Plan.Held));
        _pcStore.Answer(true);
        await Run((s, _) => s.Connect());
        Assert.Equal("PC sửa", _phone.ReadText("a"));
    }

    [Fact]
    public async Task One_bad_file_does_not_stop_the_session()
    {
        _phone.Write("a", "1");
        await Run((s, client) =>
        {
            s.Connect();
            Assert.Throws<SyncFileException>(() => client.Read("không có"));
            Assert.Throws<SyncFileException>(() => client.Write("../ngoài", [1], null)); // F2 qua mạng
            _phone.Write("b", "2");
            s.SyncOnce();
            AssertConverged(_phone, _pc);
        });
    }

    [Fact]
    public async Task Unavailable_pc_folder_stops_the_session()
    {
        _phone.Write("a", "1");
        await Run((s, _) =>
        {
            s.Connect();
            _pc.Unavailable = true;
            Assert.Throws<IOException>(() => s.SyncOnce());
            Assert.True(_phone.Exists("a"));
        }, bye: false);
    }
}
