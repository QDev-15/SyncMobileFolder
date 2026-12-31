namespace SyncMobile.Core.Sync;

public enum SyncOpKind
{
    CopyLocalToRemote,
    CopyRemoteToLocal,
    DeleteLocal,
    DeleteRemote,
    RenameLocal,
    RenameRemote,
}

/// <summary>Một thao tác đồng bộ nguyên thủy. NewPath chỉ dùng cho Rename*.</summary>
public sealed record SyncOp(SyncOpKind Kind, string Path, string? NewPath = null);

/// <summary>Mô tả một xung đột đã được giải quyết bằng cách giữ cả hai bản.</summary>
public sealed record Conflict(string Path, string WinnerDevice, string LoserDevice, string ConflictPath);

/// <summary>Kế hoạch đồng bộ: danh sách thao tác + danh sách xung đột (để báo người dùng).</summary>
public sealed record SyncPlan(IReadOnlyList<SyncOp> Ops, IReadOnlyList<Conflict> Conflicts)
{
    /// <summary>Thay đổi của PC đang chờ người dùng trả lời, lượt này để nguyên.</summary>
    public IReadOnlyList<string> Held { get; init; } = [];

    /// <summary>PC khác điện thoại một cách bất thường; bản PC đã vào thùng rác (cần báo người dùng).</summary>
    public IReadOnlyList<string> ReplacedOnPc { get; init; } = [];

    public bool IsEmpty => Ops.Count == 0;
}
