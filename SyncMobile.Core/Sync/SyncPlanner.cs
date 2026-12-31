using SyncMobile.Core.Diff;
using SyncMobile.Core.Models;

namespace SyncMobile.Core.Sync;

/// <summary>
/// Trái tim của đồng bộ hai chiều: 3-way merge. Với mỗi path, so (base↔local) và (base↔remote)
/// để biết mỗi bên đã làm gì, rồi quyết định thao tác sao cho hai bên HỘI TỤ (giống hệt nhau)
/// mà KHÔNG mất dữ liệu. Thuần tuý, không I/O → test kỹ được.
///
/// Quy tắc xung đột (cùng tệp đổi khác nhau ở hai bên): giữ CẢ HAI. ƯU TIÊN ĐIỆN THOẠI (anh Quỳnh
/// chốt 2026-12-31): bản trên điện thoại giữ tên gốc, bản PC đổi thành tên "(xung đột …)", bất kể bên
/// nào sửa sau. Chỉ khi không phân biệt được (hai bên cùng loại/không rõ loại) mới so thời gian sửa,
/// hoà thì so tên thiết bị (ổn định, luôn hội tụ).
/// </summary>
public sealed class SyncPlanner
{
    public SyncPlan Plan(FolderSnapshot baseSnap, FolderSnapshot local, FolderSnapshot remote,
                         string localDevice, string remoteDevice,
                         DeviceKind localKind = DeviceKind.Unknown, DeviceKind remoteKind = DeviceKind.Unknown)
    {
        var ops = new List<SyncOp>();
        var conflicts = new List<Conflict>();
        var taken = TakenNames(baseSnap, local, remote);

        foreach (var path in Readable(baseSnap, local, remote))
            PlanPath(path, baseSnap, local, remote, localDevice, remoteDevice, localKind, remoteKind, taken, ops, conflicts);

        return new SyncPlan(ops, conflicts);
    }

    /// <summary>
    /// Kế hoạch giữa điện thoại (vai local) và PC (vai remote).
    /// <para><paramref name="live"/> = false (vừa kết nối): PC theo đúng điện thoại, không gửi gì ngược lại.</para>
    /// <para><paramref name="live"/> = true (đang kết nối): hai chiều, mâu thuẫn thì điện thoại thắng.</para>
    /// <paramref name="pending"/> là thay đổi của PC chưa kịp gửi ở phiên trước, kèm câu trả lời của người
    /// dùng: null = chưa trả lời (để nguyên), true = gửi sang điện thoại, false = lấy theo điện thoại.
    /// </summary>
    public SyncPlan PlanPhonePc(FolderSnapshot baseSnap, FolderSnapshot phone, FolderSnapshot pc,
                                string phoneName, string pcName, bool live, IReadOnlyDictionary<string, bool?> pending)
    {
        var ops = new List<SyncOp>();
        var conflicts = new List<Conflict>();
        var held = new List<string>();
        var replaced = new List<string>();
        var taken = TakenNames(baseSnap, phone, pc);

        foreach (var path in Readable(baseSnap, phone, pc))
        {
            var ph = phone.Get(path);
            var p = pc.Get(path);
            if (ph?.Hash == p?.Hash) continue;

            bool pcChanged = p?.Hash != baseSnap.Get(path)?.Hash;
            bool? answer = null;
            bool isPending = pcChanged && pending.TryGetValue(path, out answer);
            if (isPending && answer is null) { held.Add(path); continue; }

            if (isPending ? answer == true : live)
            {
                PlanPath(path, baseSnap, phone, pc, phoneName, pcName, DeviceKind.Mobile, DeviceKind.Pc, taken, ops, conflicts);
                continue;
            }

            ops.Add(new(ph is null ? SyncOpKind.DeleteRemote : SyncOpKind.CopyLocalToRemote, path));
            if (pcChanged && p is not null && !isPending) replaced.Add(path);
        }

        return new SyncPlan(ops, conflicts) { Held = held, ReplacedOnPc = replaced };
    }

    private static IEnumerable<string> Readable(FolderSnapshot baseSnap, FolderSnapshot a, FolderSnapshot b)
        => DiffEngine.AllPaths(baseSnap, a, b).Where(p => !a.Unreadable.Contains(p) && !b.Unreadable.Contains(p));

    // Không phân biệt hoa/thường, vì trên Windows hai tên đó là một tệp.
    private static HashSet<string> TakenNames(params FolderSnapshot[] snaps)
        => new(snaps.SelectMany(s => s.Paths.Concat(s.Unreadable)), StringComparer.OrdinalIgnoreCase);

    private static void PlanPath(string path, FolderSnapshot baseSnap,
        FolderSnapshot local, FolderSnapshot remote, string localDevice, string remoteDevice,
        DeviceKind localKind, DeviceKind remoteKind, HashSet<string> taken, List<SyncOp> ops, List<Conflict> conflicts)
    {
        var lc = DiffEngine.Classify(baseSnap.Get(path), local.Get(path));
        var rc = DiffEngine.Classify(baseSnap.Get(path), remote.Get(path));
        bool localIsPhone = localKind == DeviceKind.Mobile, remoteIsPhone = remoteKind == DeviceKind.Mobile;

        // 1) Không bên nào đổi.
        if (lc == ChangeKind.Unchanged && rc == ChangeKind.Unchanged) return;

        // 2) Chỉ local đổi → áp local sang remote.
        if (rc == ChangeKind.Unchanged)
        {
            if (lc is ChangeKind.Added or ChangeKind.Modified) ops.Add(new(SyncOpKind.CopyLocalToRemote, path));
            else if (lc == ChangeKind.Deleted) ops.Add(new(SyncOpKind.DeleteRemote, path));
            return;
        }

        // 3) Chỉ remote đổi → áp remote sang local.
        if (lc == ChangeKind.Unchanged)
        {
            if (rc is ChangeKind.Added or ChangeKind.Modified) ops.Add(new(SyncOpKind.CopyRemoteToLocal, path));
            else if (rc == ChangeKind.Deleted) ops.Add(new(SyncOpKind.DeleteLocal, path));
            return;
        }

        // 4) Cả hai cùng đổi.
        // 4a) Cả hai cùng xoá → đã hội tụ, không làm gì.
        if (lc == ChangeKind.Deleted && rc == ChangeKind.Deleted) return;

        // 4b) Điện thoại xoá, PC sửa → xoá theo điện thoại (bản PC vào thùng rác).
        if (lc == ChangeKind.Deleted && localIsPhone && !remoteIsPhone) { ops.Add(new(SyncOpKind.DeleteRemote, path)); return; }
        if (rc == ChangeKind.Deleted && remoteIsPhone && !localIsPhone) { ops.Add(new(SyncOpKind.DeleteLocal, path)); return; }

        //     Còn lại (PC xoá, điện thoại sửa; hoặc không rõ loại máy) → giữ bản còn nội dung.
        if (lc == ChangeKind.Deleted) { ops.Add(new(SyncOpKind.CopyRemoteToLocal, path)); return; }
        if (rc == ChangeKind.Deleted) { ops.Add(new(SyncOpKind.CopyLocalToRemote, path)); return; }

        // 4c) Cả hai cùng thêm/sửa.
        var le = local.Get(path)!;
        var re = remote.Get(path)!;
        if (le.Hash == re.Hash) return; // trùng nội dung → đã hội tụ.

        // 4d) Xung đột thật → giữ cả hai.
        bool localWins = localIsPhone != remoteIsPhone
            ? localIsPhone
            : le.ModifiedUnixMs != re.ModifiedUnixMs
            ? le.ModifiedUnixMs > re.ModifiedUnixMs
            : string.CompareOrdinal(localDevice, remoteDevice) > 0;

        if (localWins)
        {
            var conflictPath = ConflictNaming.MakeUnique(path, remoteDevice, re.ModifiedUnixMs, taken.Contains);
            taken.Add(conflictPath);
            ops.Add(new(SyncOpKind.RenameRemote, path, conflictPath)); // remote giữ bản của nó thành (xung đột)
            ops.Add(new(SyncOpKind.CopyLocalToRemote, path));          // remote nhận bản local làm tên gốc
            ops.Add(new(SyncOpKind.CopyRemoteToLocal, conflictPath));  // local nhận bản remote (tên xung đột)
            conflicts.Add(new(path, localDevice, remoteDevice, conflictPath));
        }
        else
        {
            var conflictPath = ConflictNaming.MakeUnique(path, localDevice, le.ModifiedUnixMs, taken.Contains);
            taken.Add(conflictPath);
            ops.Add(new(SyncOpKind.RenameLocal, path, conflictPath));
            ops.Add(new(SyncOpKind.CopyRemoteToLocal, path));
            ops.Add(new(SyncOpKind.CopyLocalToRemote, conflictPath));
            conflicts.Add(new(path, remoteDevice, localDevice, conflictPath));
        }
    }
}
