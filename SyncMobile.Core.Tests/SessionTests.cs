using SyncMobile.Core.Abstractions;
using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Models;
using SyncMobile.Core.Sync;
using Xunit;
using static SyncMobile.Core.Tests.TestHelpers;

namespace SyncMobile.Core.Tests;

/// <summary>Các case trong docs/SYNC-CASES.md. Tên test bắt đầu bằng mã case.</summary>
public class SessionTests
{
    private readonly InMemoryFileSystem _phone = new(), _pc = new();
    private readonly MemoryPairStore _phoneStore = new(), _pcStore = new();
    private SyncSession _session = null!;
    private string _folderId = "f";
    private LocalEndpoint _pcEnd = null!;

    private SyncResult Connect(Func<ISyncEndpoint, ISyncEndpoint>? wrapPhone = null, Func<ISyncEndpoint, ISyncEndpoint>? wrapPc = null)
    {
        var phone = new LocalEndpoint(_phone, new PeerInfo("Phone", "phone-id", DeviceKind.Mobile), _phoneStore);
        _pcEnd = new LocalEndpoint(_pc, new PeerInfo("PC", "pc-id", DeviceKind.Pc), _pcStore);
        _session = new SyncSession(wrapPhone?.Invoke(phone) ?? phone, wrapPc?.Invoke(_pcEnd) ?? _pcEnd, _folderId);
        return _session.Connect();
    }

    private SyncResult Live() => _session.SyncOnce();
    private void Disconnect() => _pcEnd.RecordUnsent(); // mất mạng, PC ghi sổ

    /// <summary>Hai bên cùng có các tệp này (nội dung "gốc") và đang kết nối.</summary>
    private void Synced(params string[] paths)
    {
        foreach (var p in paths) _phone.Write(p, "gốc");
        Connect();
        AssertConverged(_phone, _pc);
    }

    // ----- N. Lúc vừa kết nối -----

    [Fact]
    public void N1_empty_pc_gets_everything()
    {
        _phone.Write("a/b.txt", "1");
        _phone.Write("c.txt", "2");
        Connect();
        AssertConverged(_phone, _pc);
    }

    [Fact]
    public void N2_only_phone_changes_flow_to_pc()
    {
        Synced("same", "edit", "gone");
        _session.Close();
        _phone.Write("edit", "mới");
        _phone.Write("add", "thêm");
        _phone.Delete("gone");

        var r = Connect();

        AssertConverged(_phone, _pc);
        Assert.Equal(3, r.Plan.Ops.Count); // "same" không bị chép lại
        Assert.Contains(("gone", "gốc"), _pc.Trash);
        Assert.Empty(_phone.Trash);
        Assert.Empty(r.Plan.ReplacedOnPc);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // PC tắt đột ngột, chưa kịp ghi sổ
    public void N3_files_deleted_on_locked_pc_come_back_and_phone_keeps_them(bool cleanClose)
    {
        Synced("a", "b");
        if (cleanClose) _session.Close();
        _pc.Delete("a");
        _pc.Delete("b");

        Connect();

        Assert.Equal("gốc", _phone.ReadText("a"));
        Assert.Equal("gốc", _pc.ReadText("a"));
        AssertConverged(_phone, _pc);
    }

    private void PcEditsThenLosesConnection()
    {
        Synced("edit", "del", "both");
        _pc.Write("edit", "PC sửa");
        _pc.Write("new", "PC thêm");
        _pc.Write("both", "PC sửa");
        _pc.Delete("del");
        Disconnect();
        _phone.Write("both", "ĐT sửa");
        _phone.Write("other", "ĐT thêm");
    }

    [Fact]
    public void N4_unsent_pc_changes_wait_for_the_answer()
    {
        PcEditsThenLosesConnection();
        var r = Connect();
        Assert.Equal(["both", "del", "edit", "new"], r.Plan.Held.Order(StringComparer.Ordinal));
        Assert.Equal("ĐT thêm", _pc.ReadText("other")); // tệp khác vẫn đồng bộ
        Assert.Equal("gốc", _phone.ReadText("edit"));
        Assert.Equal("PC sửa", _pc.ReadText("edit"));

        // Chưa trả lời: các lượt sau vẫn để nguyên, và không quên câu hỏi khi kết nối lại.
        Live();
        Assert.Equal("gốc", _phone.ReadText("edit"));
        Disconnect();
        Assert.Equal(4, Connect().Plan.Held.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // trả lời trước khi kết nối lại
    public void N4_yes_sends_to_phone_and_conflict_keeps_both(bool answerWhileConnected)
    {
        PcEditsThenLosesConnection();
        SyncResult r;
        if (answerWhileConnected) { Connect(); _pcStore.Answer(true); r = Live(); }
        else { _pcStore.Answer(true); r = Connect(); }

        Assert.Equal("PC sửa", _phone.ReadText("edit"));
        Assert.Equal("PC thêm", _phone.ReadText("new"));
        Assert.False(_phone.Exists("del"));
        Assert.Contains(("del", "gốc"), _phone.Trash);
        Assert.Equal("ĐT sửa", _pc.ReadText("both"));
        Assert.Equal("PC sửa", _phone.ReadText(Assert.Single(r.Plan.Conflicts).ConflictPath));
        AssertConverged(_phone, _pc);
        Assert.Empty(_pcStore.LoadJournal().Pending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void N4_no_takes_phone_version_and_trashes_pc_version(bool answerWhileConnected)
    {
        PcEditsThenLosesConnection();
        if (answerWhileConnected) { Connect(); _pcStore.Answer(false); Live(); }
        else { _pcStore.Answer(false); Connect(); }

        Assert.Equal("gốc", _phone.ReadText("edit"));
        Assert.Equal("gốc", _pc.ReadText("del"));
        Assert.False(_phone.Exists("new"));
        Assert.Contains(("new", "PC thêm"), _pc.Trash);
        Assert.Contains(("edit", "PC sửa"), _pc.Trash);
        AssertConverged(_phone, _pc);
        Assert.Empty(_phone.Trash);
        Assert.Empty(_pcStore.LoadJournal().Pending);
    }

    [Fact]
    public void N4_after_pc_crash_edits_are_asked_not_dropped()
    {
        Synced("a");
        _pc.Write("a", "PC sửa"); // PC tắt đột ngột: không có RecordUnsent
        var r = Connect();
        Assert.Equal(["a"], r.Plan.Held);
    }

    [Fact]
    public void N4_deletion_made_while_connected_is_asked_after_pc_crash_mid_sync()
    {
        Synced("a");
        _session.Close();
        Connect(wrapPhone: e => new HookEndpoint(e, null, failAfter: 0));
        _pc.Delete("a");
        Assert.Throws<IOException>(() => Live()); // đứt trước khi điện thoại kịp xoá, PC tắt luôn
        Assert.Equal(["a"], Connect().Plan.Held);
        Assert.True(_phone.Exists("a"));
    }

    [Fact]
    public void N5_pc_differs_without_record_phone_wins_and_reports()
    {
        Synced("a");
        _session.Close();
        _pc.Write("a", "bị sửa lén");
        _pc.Write("la", "file lạ");

        var r = Connect();

        AssertConverged(_phone, _pc);
        Assert.Equal("gốc", _pc.ReadText("a"));
        Assert.Equal(["a", "la"], r.Plan.ReplacedOnPc.Order(StringComparer.Ordinal));
        Assert.Contains(("la", "file lạ"), _pc.Trash);
        Assert.Contains(("a", "bị sửa lén"), _pc.Trash);
    }

    [Fact]
    public void N6_unpaired_pc_folder_with_files_is_refused_untouched()
    {
        _phone.Write("a", "1");
        _pc.Write("riêng.doc", "của tôi");
        Assert.Throws<SyncRefusedException>(() => Connect());
        Assert.Equal(["riêng.doc"], _pc.ListFiles());
    }

    [Fact]
    public void N7_phone_deletes_everything_pc_follows_into_trash()
    {
        Synced("a", "b");
        _session.Close();
        _phone.Delete("a");
        _phone.Delete("b");
        Connect();
        Assert.Empty(_pc.ListFiles());
        Assert.Equal(2, _pc.Trash.Count);
    }

    [Fact]
    public void N8_unreadable_phone_folder_stops_without_deleting()
    {
        Synced("a");
        _phone.Unavailable = true;
        Assert.Throws<FolderUnavailableException>(() => Live());
        _session.Close();
        Assert.Throws<FolderUnavailableException>(() => Connect());
        Assert.Equal("gốc", _pc.ReadText("a"));
    }

    [Fact]
    public void N8_different_phone_folder_is_refused()
    {
        Synced("a");
        _session.Close();
        var other = new LocalEndpoint(new InMemoryFileSystem(), new PeerInfo("Phone", "phone-id", DeviceKind.Mobile), new MemoryPairStore());
        Assert.Throws<SyncRefusedException>(() => new SyncSession(other, _pcEnd, "f").Connect());
        Assert.Equal("gốc", _pc.ReadText("a"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // đứt mạng giữa lúc đang chuyển folder
    public void N10_changing_phone_folder_replaces_everything_on_pc(bool interrupted)
    {
        Synced("cũ1", "cũ2", "chung");
        _pc.Write("cũ1", "PC sửa chưa kịp gửi");
        Disconnect();
        foreach (var p in _phone.ListFiles()) _phone.Delete(p); // folder khác = nội dung khác
        _phone.Write("mới1", "1");
        _phone.Write("mới2", "2");
        _phone.Write("chung", "gốc");
        _folderId = "folder khác";

        if (interrupted)
        {
            Assert.Throws<IOException>(() => Connect(wrapPhone: e => new HookEndpoint(e, null, failAfter: 1)));
            Disconnect();
        }
        var r = Connect();

        Assert.Empty(r.Plan.Held); // không hỏi về file của folder cũ
        AssertConverged(_phone, _pc);
        Assert.Equal(["chung", "mới1", "mới2"], _pc.ListFiles());
        Assert.Contains(("cũ1", "PC sửa chưa kịp gửi"), _pc.Trash);
        Assert.Contains(("cũ2", "gốc"), _pc.Trash);
        Assert.Empty(_phone.Trash);
    }

    [Fact]
    public void Unchanged_files_are_not_read_again()
    {
        Synced("a", "b");
        _phone.Locked.Add("a"); // đọc lại là lỗi ngay
        Assert.Empty(Live().Skipped);
    }

    // ----- A, B. Đang kết nối -----

    [Fact]
    public void Live_changes_flow_both_ways()
    {
        Synced("a", "b", "c", "d");
        _pc.Write("a", "PC sửa");
        _pc.Write("pc-new", "x");
        _pc.Delete("b");
        _phone.Write("c", "ĐT sửa");
        _phone.Delete("d");
        Live();
        AssertConverged(_phone, _pc);
        Assert.Equal("PC sửa", _phone.ReadText("a"));
        Assert.Equal(["a", "c", "pc-new"], _phone.ListFiles());
    }

    [Fact]
    public void A4_same_new_name_phone_keeps_name()
    {
        Synced();
        _phone.Write("a.txt", "ĐT");
        _pc.Write("a.txt", "PC");
        var c = Assert.Single(Live().Plan.Conflicts);
        AssertConverged(_phone, _pc);
        Assert.Equal("ĐT", _pc.ReadText("a.txt"));
        Assert.Equal("PC", _phone.ReadText(c.ConflictPath));
    }

    [Fact]
    public void A7_same_edit_is_noop()
    {
        Synced("a");
        _phone.Write("a", "giống");
        _pc.Write("a", "giống");
        Assert.True(Live().Plan.IsEmpty);
        // và được ghi nhớ là đã giống nhau: xoá ở một bên thì bên kia xoá theo
        _pc.Delete("a");
        Live();
        Assert.False(_phone.Exists("a"));
    }

    [Fact]
    public void A12_pc_deletes_phone_edits_keeps_phone()
    {
        Synced("a");
        _pc.Delete("a");
        _phone.Write("a", "ĐT sửa");
        Live();
        Assert.Equal("ĐT sửa", _pc.ReadText("a"));
    }

    [Fact]
    public void A13_phone_deletes_pc_edits_goes_to_pc_trash()
    {
        Synced("a");
        _phone.Delete("a");
        _pc.Write("a", "PC sửa");
        Live();
        Assert.Empty(_pc.ListFiles());
        Assert.Contains(("a", "PC sửa"), _pc.Trash);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void B1_B2_rename_is_followed(bool onPhone)
    {
        Synced("cũ", "x");
        (onPhone ? _phone : _pc).Rename("cũ", "mới");
        Live();
        AssertConverged(_phone, _pc);
        Assert.Equal(["mới", "x"], _phone.ListFiles());
    }

    [Fact]
    public void B4_pc_renames_phone_edits_old_name_keeps_both()
    {
        Synced("cũ");
        _pc.Rename("cũ", "mới");
        _phone.Write("cũ", "ĐT sửa");
        Live();
        AssertConverged(_phone, _pc);
        Assert.Equal("ĐT sửa", _pc.ReadText("cũ"));
        Assert.Equal("gốc", _phone.ReadText("mới"));
    }

    [Fact]
    public void B6_two_files_renamed_to_same_name()
    {
        Synced();
        _phone.Write("1", "một");
        _phone.Write("2", "hai");
        Live();
        _phone.Rename("1", "chung");
        _pc.Rename("2", "chung");
        var c = Assert.Single(Live().Plan.Conflicts);
        AssertConverged(_phone, _pc);
        Assert.Equal("một", _pc.ReadText("chung"));
        Assert.Equal("hai", _phone.ReadText(c.ConflictPath));
    }

    [Fact]
    public void B7_phone_deletes_folder_while_pc_adds_to_it()
    {
        Synced("dir/a", "dir/b");
        _phone.Delete("dir/a");
        _phone.Delete("dir/b");
        _pc.Write("dir/mới", "PC");
        Live();
        AssertConverged(_phone, _pc);
        Assert.Equal(["dir/mới"], _phone.ListFiles());
    }

    // ----- C. Thay đổi, gián đoạn giữa chừng -----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void C1_C2_changes_during_sync_survive(bool onPhone)
    {
        var fs = onPhone ? _phone : _pc;
        Synced("a", "z");
        _phone.Write("a", "kích hoạt một lượt chép"); // Read("a") sẽ chạy móc bên dưới
        _session.Close();
        bool done = false;
        Connect(wrapPhone: e => new HookEndpoint(e, () =>
        {
            if (done) return;
            done = true;
            fs.Write("thêm giữa chừng", "mới");
            fs.Write("z", "sửa giữa chừng");
        }));
        Live();
        AssertConverged(_phone, _pc);
        Assert.Equal("mới", _pc.ReadText("thêm giữa chừng"));
        Assert.Equal("sửa giữa chừng", _phone.ReadText("z"));
    }

    [Fact]
    public void C3_target_edited_after_scan_is_not_overwritten()
    {
        Synced("a");
        _session.Close();
        Connect(wrapPhone: e => new HookEndpoint(e, () => _pc.Write("a", "PC vừa sửa")));
        _phone.Write("a", "ĐT sửa");
        Assert.Equal("a", Assert.Single(Live().Skipped).Path);
        Assert.Equal("PC vừa sửa", _pc.ReadText("a"));
    }

    [Fact]
    public void C2_source_edited_while_copying_is_skipped_then_synced()
    {
        Synced("a");
        _session.Close();
        int n = 0;
        Connect(wrapPhone: e => new HookEndpoint(e, () => { if (n++ == 0) _phone.Write("a", "bản cuối"); }));
        _phone.Write("a", "bản giữa");
        Assert.Single(Live().Skipped);
        Live();
        Assert.Equal("bản cuối", _pc.ReadText("a"));
    }

    [Fact]
    public void C4_connection_lost_at_every_step_never_loses_data()
    {
        for (int failAt = 0; failAt < 12; failAt++)
        {
            var t = new SessionTests();
            t.Synced("edit", "del", "both", "pc-edit");
            t._session.Close();
            t.Connect(wrapPhone: e => new HookEndpoint(e, null, failAt));
            t._phone.Write("edit", "ĐT sửa");
            t._phone.Delete("del");
            t._phone.Write("both", "ĐT both");
            t._pc.Write("both", "PC both");
            t._pc.Write("pc-edit", "PC sửa");
            t._pc.Write("pc-new", "PC thêm");
            try { t.Live(); } catch (IOException) { }
            t.Disconnect();

            t._pcStore.Answer(true);
            t.Connect();
            t.Live();

            AssertConverged(t._phone, t._pc);
            Assert.Equal("ĐT sửa", t._pc.ReadText("edit"));
            Assert.Equal("ĐT both", t._pc.ReadText("both"));
            Assert.Equal("PC sửa", t._phone.ReadText("pc-edit"));
            Assert.Equal("PC thêm", t._phone.ReadText("pc-new"));
            Assert.False(t._pc.Exists("del"));
            Assert.Contains(t._phone.ListFiles(), p => t._phone.ReadText(p) == "PC both");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void C6_locked_file_is_skipped_not_treated_as_deleted(bool onPhone)
    {
        var fs = onPhone ? _phone : _pc;
        Synced("khoá", "a");
        fs.Write("khoá", "gốc"); // vừa bị đụng tới (giờ sửa đổi), rồi bị khoá
        fs.Locked.Add("khoá");
        _phone.Write("a", "mới");
        var r = Live();
        Assert.Equal("khoá", Assert.Single(r.Skipped).Path);
        Assert.Equal("mới", _pc.ReadText("a"));
        fs.Locked.Clear();
        Assert.True(Live().Plan.IsEmpty);
        Assert.Equal("gốc", _phone.ReadText("khoá"));
        Assert.Equal("gốc", _pc.ReadText("khoá"));
    }

    // ----- D, E -----

    [Fact]
    public void D1_overwritten_version_goes_to_trash()
    {
        Synced("a");
        _pc.Write("a", "PC sửa");
        Live();
        Assert.Contains(("a", "gốc"), _phone.Trash);
    }

    [Fact]
    public void E4_conflict_name_never_overwrites()
    {
        Synced("a.txt");
        for (int i = 1; i <= 3; i++)
        {
            _phone.Write("a.txt", $"ĐT {i}");
            _pc.Write("a.txt", "PC " + new string('x', i), modifiedUnixMs: 5000); // cùng giờ -> cùng tên bản xung đột
            Live();
            AssertConverged(_phone, _pc);
        }
        var texts = _phone.ListFiles().Select(_phone.ReadText).ToArray();
        Assert.Equal(["PC x", "PC xx", "PC xxx", "ĐT 3"], texts.Order(StringComparer.Ordinal));
        Assert.Contains(_phone.ListFiles(), p => p.EndsWith("_(2).txt"));
    }

    [Fact]
    public void Needs_exactly_one_phone()
    {
        var e = new LocalEndpoint(_pc, new PeerInfo("PC", "1", DeviceKind.Pc), _pcStore);
        Assert.Throws<SyncRefusedException>(() => new SyncSession(e, e, "f"));
    }

    /// <summary>Chèn hành động lúc đang chép, hoặc giả lập đứt mạng sau n lệnh đọc/ghi/xoá.</summary>
    private sealed class HookEndpoint(ISyncEndpoint inner, Action? onRead, int failAfter = int.MaxValue) : ISyncEndpoint
    {
        private int _calls;
        private void Step() { if (_calls++ >= failAfter) throw new IOException("đứt mạng"); }

        public PeerInfo Info => inner.Info;
        public PairState Open() => inner.Open();
        public FolderSnapshot Scan() => inner.Scan();
        public byte[] Read(string path) { Step(); onRead?.Invoke(); return inner.Read(path); }
        public void Write(string path, byte[] data, FileStat? expected) { Step(); inner.Write(path, data, expected); }
        public void Delete(string path, FileStat expected) { Step(); inner.Delete(path, expected); }
        public void Move(string from, string to, FileStat expected) { Step(); inner.Move(from, to, expected); }
        public void MarkPaired(string f) => inner.MarkPaired(f);
        public IReadOnlyDictionary<string, bool?> GetPending() => inner.GetPending();
        public void SetPending(IReadOnlyCollection<string> paths) => inner.SetPending(paths);
        public void SetSessionOpen(bool open) => inner.SetSessionOpen(open);
        public void Commit(FolderSnapshot newBase) => inner.Commit(newBase);
    }
}
