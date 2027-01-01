using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Diff;
using SyncMobile.Core.Models;

namespace SyncMobile.Core.Sync;

/// <summary>Một tệp không xử lý được ở lượt này, kèm lý do để báo người dùng.</summary>
public sealed record SkippedFile(string Path, string Reason);

/// <summary>
/// Thực thi SyncPlan giữa hai đầu. Làm trọn từng tệp một: lỗi ở tệp nào thì bỏ qua tệp đó và làm tiếp.
/// Tệp có xoá làm sau cùng, để khi đổi tên thì bản tên mới đã sang tới nơi rồi mới xoá tên cũ.
///
/// Trước khi ghi/xoá luôn đối chiếu với lúc quét; base mới CHỈ gồm những tệp thật sự đã giống nhau
/// hai bên. Nhờ vậy tệp thêm/sửa giữa chừng không bao giờ bị coi nhầm là "đã đồng bộ".
/// </summary>
public sealed class SyncExecutor
{
    private readonly ISyncEndpoint _local, _remote;
    private readonly FolderSnapshot _baseSnap, _l, _r;
    private readonly List<SkippedFile> _skipped = new();
    private readonly Action<SyncProgress>? _onProgress;

    public SyncExecutor(ISyncEndpoint local, ISyncEndpoint remote,
                        FolderSnapshot baseSnap, FolderSnapshot localSnap, FolderSnapshot remoteSnap,
                        Action<SyncProgress>? onProgress = null)
    {
        _onProgress = onProgress;
        _local = local;
        _remote = remote;
        _baseSnap = baseSnap;
        _l = localSnap.Clone();
        _r = remoteSnap.Clone();
    }

    public (FolderSnapshot NewBase, IReadOnlyList<SkippedFile> Skipped) Apply(SyncPlan plan)
    {
        foreach (var p in _l.Unreadable.Union(_r.Unreadable)) _skipped.Add(new(p, "đang được phần mềm khác dùng"));

        var owner = plan.Conflicts.ToDictionary(c => c.ConflictPath, c => c.Path, StringComparer.Ordinal);
        var files = plan.Ops.GroupBy(o => owner.GetValueOrDefault(o.Path, o.Path)).OrderBy(g => g.Any(IsDelete)).ToList();
        for (int i = 0; i < files.Count; i++)
        {
            var file = files[i];
            _onProgress?.Invoke(Progress(i, files.Count, file));
            try
            {
                foreach (var op in file) ApplyOne(op);
            }
            catch (SyncFileException ex)
            {
                _skipped.Add(new(file.Key, ex.Message));
            }
        }
        return (NewBase(), _skipped);
    }

    /// <summary>Báo TRƯỚC khi làm tệp, để người dùng thấy đúng tệp đang chạy.</summary>
    private SyncProgress Progress(int done, int total, IGrouping<string, SyncOp> file)
    {
        var op = file.FirstOrDefault(o => o.Kind is SyncOpKind.CopyLocalToRemote or SyncOpKind.CopyRemoteToLocal);
        var main = op ?? file.First();
        bool toRemote = main.Kind is SyncOpKind.CopyLocalToRemote or SyncOpKind.DeleteRemote or SyncOpKind.RenameRemote;
        return new SyncProgress(SyncPhase.Syncing, done, total, file.Key, toRemote, op is not null, ((toRemote ? _l : _r).Get(main.Path)?.Size) ?? 0);
    }

    private static bool IsDelete(SyncOp op) => op.Kind is SyncOpKind.DeleteLocal or SyncOpKind.DeleteRemote;

    private void ApplyOne(SyncOp op)
    {
        switch (op.Kind)
        {
            case SyncOpKind.RenameLocal: Move(_local, _l, op); break;
            case SyncOpKind.RenameRemote: Move(_remote, _r, op); break;
            case SyncOpKind.CopyLocalToRemote: Copy(_local, _l, _remote, _r, op.Path); break;
            case SyncOpKind.CopyRemoteToLocal: Copy(_remote, _r, _local, _l, op.Path); break;
            case SyncOpKind.DeleteLocal: Delete(_local, _l, op.Path); break;
            case SyncOpKind.DeleteRemote: Delete(_remote, _r, op.Path); break;
        }
    }

    private static void Move(ISyncEndpoint side, FolderSnapshot snap, SyncOp op)
    {
        var e = snap.Get(op.Path)!;
        side.Move(op.Path, op.NewPath!, Stat(e)!.Value);
        snap.Remove(op.Path);
        snap.Set(e with { Path = op.NewPath! });
    }

    private static void Copy(ISyncEndpoint src, FolderSnapshot srcSnap, ISyncEndpoint dst, FolderSnapshot dstSnap, string path)
    {
        var e = srcSnap.Get(path)!;
        var data = src.Read(path);
        if (SnapshotScanner.HashBytes(data) != e.Hash) throw new SyncFileException($"Tệp '{path}' đang được sửa, để lần sau.");
        dst.Write(path, data, Stat(dstSnap.Get(path)));
        dstSnap.Set(e);
    }

    private static void Delete(ISyncEndpoint side, FolderSnapshot snap, string path)
    {
        side.Delete(path, Stat(snap.Get(path))!.Value);
        snap.Remove(path);
    }

    private static FileStat? Stat(FileEntry? e) => e is null ? null : new FileStat(e.Size, e.ModifiedUnixMs);

    private FolderSnapshot NewBase()
    {
        var result = new FolderSnapshot();
        foreach (var path in DiffEngine.AllPaths(_baseSnap, _l, _r))
        {
            bool unreadable = _l.Unreadable.Contains(path) || _r.Unreadable.Contains(path);
            var l = _l.Get(path);
            // Chưa giống nhau (bỏ qua, chờ trả lời…) thì giữ nguyên ghi nhớ cũ để lần sau xét lại.
            var entry = !unreadable && l?.Hash == _r.Get(path)?.Hash ? l : _baseSnap.Get(path);
            if (entry is not null) result.Set(entry);
        }
        return result;
    }
}
