using SyncMobile.Core.Diff;
using SyncMobile.Core.Models;

namespace SyncMobile.Core.Sync;

/// <summary>Kết quả một lượt đồng bộ.</summary>
public sealed class SyncResult
{
    public required FolderSnapshot NewBase { get; init; }
    public required SyncPlan Plan { get; init; }
    public required IReadOnlyList<SkippedFile> Skipped { get; init; }
}

/// <summary>
/// Một lần điện thoại nối với PC (quy tắc trong docs/SYNC-CASES.md):
/// <list type="number">
/// <item><see cref="Connect"/>: PC theo đúng điện thoại, không gửi gì ngược lại. Ngoại lệ: thay đổi của
/// PC chưa kịp gửi lần trước, và chỉ khi người dùng đồng ý.</item>
/// <item><see cref="SyncOnce"/>: gọi lặp lại trong lúc đang nối. Hai chiều, điện thoại thắng.</item>
/// <item><see cref="Close"/>: ngắt chủ động. Mất mạng thì PC gọi <see cref="LocalEndpoint.RecordUnsent"/>.</item>
/// </list>
/// </summary>
public sealed class SyncSession
{
    private readonly ISyncEndpoint _phone, _pc;
    private FolderSnapshot? _base;
    private HashSet<string> _held = new(StringComparer.Ordinal);

    private readonly string _folderId;
    private readonly Action<SyncProgress>? _onProgress;
    private HashSet<string> _stuck = new(StringComparer.Ordinal);

    /// <param name="folderId">Mã của folder người dùng đang chọn trên điện thoại (xem PairStore.FolderId).</param>
    /// <param name="onProgress">Chỉ được gọi khi có việc để làm; lượt lặp không có gì mới thì im lặng.</param>
    public SyncSession(ISyncEndpoint a, ISyncEndpoint b, string folderId, Action<SyncProgress>? onProgress = null)
    {
        _onProgress = onProgress;
        _folderId = folderId;
        (_phone, _pc) = (a.Info.Kind, b.Info.Kind) switch
        {
            (DeviceKind.Mobile, DeviceKind.Pc) => (a, b),
            (DeviceKind.Pc, DeviceKind.Mobile) => (b, a),
            _ => throw new SyncRefusedException("Cần đúng một điện thoại và một máy tính."),
        };
    }

    public SyncResult Connect()
    {
        var phoneState = _phone.Open();
        var phoneSnap = _phone.Scan(); // không đọc được thì ném lỗi tại đây, chưa đụng gì tới PC
        var pcState = _pc.Open();
        var pcSnap = _pc.Scan();

        if (pcState.FolderId == _folderId && phoneState.FolderId != _folderId && pcState.Base.Count > 0)
            throw new SyncRefusedException("Folder trên điện thoại đã bị thay bằng folder khác. Hãy chọn lại folder.", phoneFolderReplaced: true);
        if (pcState.FolderId is null && pcSnap.Count + pcSnap.Unreadable.Count > 0)
            throw new SyncRefusedException("Folder trên PC đã có file riêng. Hãy chọn một folder trống.");

        _phone.MarkPaired(_folderId);
        if (pcState.FolderId is not null && pcState.FolderId != _folderId)
        {
            // Điện thoại đổi folder: PC bỏ hết nội dung cũ. Ghi nhớ nguyên trạng PC để không tệp cũ nào bị coi
            // là "PC vừa thêm"; bước đồng bộ bên dưới sẽ đưa chúng vào thùng rác và chép folder mới sang.
            // Ghi mã folder SAU CÙNG: đứt giữa chừng thì lần sau làm lại từ đầu.
            _pc.Commit(pcSnap);
            _pc.SetPending([]);
            _pc.SetSessionOpen(false);
            pcState = pcState with { Base = pcSnap, Journal = PcJournal.Empty };
        }
        _pc.MarkPaired(_folderId);

        if (pcState.Journal.SessionOpen)
        {
            // Lần trước PC tắt đột ngột, không kịp ghi sổ. Hỏi về tệp thêm/sửa; tệp thiếu thì chép lại
            // từ điện thoại, vì không phân biệt được với việc xoá bản trên PC lúc chưa kết nối.
            var changed = DiffEngine.Diff(pcState.Base, pcSnap).Where(d => d.Value != ChangeKind.Deleted).Select(d => d.Key);
            _pc.SetPending(pcState.Journal.Pending.Keys.Union(changed).ToArray());
        }
        _pc.SetSessionOpen(true);

        _base = pcState.Base;
        return Run(phoneSnap, pcSnap, live: false, _pc.GetPending());
    }

    public SyncResult SyncOnce()
    {
        if (_base is null) throw new InvalidOperationException("Phải gọi Connect trước.");
        var phoneSnap = _phone.Scan();
        var pcSnap = _pc.Scan();
        // Chỉ những tệp còn chờ từ phiên trước mới phải hỏi; thay đổi trong phiên này đồng bộ luôn.
        var pending = _pc.GetPending().Where(p => _held.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        return Run(phoneSnap, pcSnap, live: true, pending);
    }

    /// <summary>Ngắt kết nối chủ động, sau khi lượt cuối đã xong.</summary>
    public void Close() => _pc.SetSessionOpen(false);

    private SyncResult Run(FolderSnapshot phoneSnap, FolderSnapshot pcSnap, bool live, IReadOnlyDictionary<string, bool?> pending)
    {
        var plan = new SyncPlanner().PlanPhonePc(_base!, phoneSnap, pcSnap, _phone.Info.Name, _pc.Info.Name, live, pending);

        // Ghi sổ TRƯỚC khi làm: đứt giữa chừng thì lần sau vẫn biết tệp nào là thay đổi của PC.
        var unsent = pending.Keys.ToHashSet(StringComparer.Ordinal);
        if (live) unsent.UnionWith(DiffEngine.Diff(_base!, pcSnap).Keys.Where(p => !pcSnap.Unreadable.Contains(p)));
        unsent.UnionWith(plan.Conflicts.Select(c => c.ConflictPath));
        if (!plan.IsEmpty) _pc.SetPending(unsent);

        // Tệp không chép được (tên cấm, quá lớn…) được thử lại ở mọi lượt: đừng báo "đang gửi" mãi vì nó.
        var owner = plan.Conflicts.ToDictionary(c => c.ConflictPath, c => c.Path, StringComparer.Ordinal);
        bool quiet = live && plan.Ops.All(o => _stuck.Contains(owner.GetValueOrDefault(o.Path, o.Path)));
        var (newBase, skipped) = new SyncExecutor(_phone, _pc, _base!, phoneSnap, pcSnap, quiet ? null : _onProgress).Apply(plan);
        _pc.Commit(newBase);
        _base = newBase;
        _stuck = skipped.Select(s => s.Path).ToHashSet(StringComparer.Ordinal);

        var notDone = skipped.Select(s => s.Path).ToHashSet(StringComparer.Ordinal);
        foreach (var c in plan.Conflicts.Where(c => notDone.Contains(c.Path))) notDone.Add(c.ConflictPath);
        _held = plan.Held.Concat(pending.Keys.Where(notDone.Contains)).ToHashSet(StringComparer.Ordinal);
        _pc.SetPending(unsent.Where(p => _held.Contains(p) || notDone.Contains(p)).ToArray());
        if (!quiet) _onProgress?.Invoke(new SyncProgress(SyncPhase.Done, newBase.Count, newBase.Count));

        return new SyncResult { NewBase = newBase, Plan = plan, Skipped = skipped };
    }
}
