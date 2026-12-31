using SyncMobile.Core.Diff;
using SyncMobile.Core.Models;
using Xunit;
using static SyncMobile.Core.Tests.TestHelpers;

namespace SyncMobile.Core.Tests;

public class DiffEngineTests
{
    [Fact]
    public void Added_when_missing_in_base()
        => Assert.Equal(ChangeKind.Added, DiffEngine.Classify(null, new FileEntry("a", 1, 1, "H1")));

    [Fact]
    public void Deleted_when_missing_in_current()
        => Assert.Equal(ChangeKind.Deleted, DiffEngine.Classify(new FileEntry("a", 1, 1, "H1"), null));

    [Fact]
    public void Modified_when_hash_differs()
        => Assert.Equal(ChangeKind.Modified,
            DiffEngine.Classify(new FileEntry("a", 1, 1, "H1"), new FileEntry("a", 1, 2, "H2")));

    [Fact]
    public void Unchanged_when_hash_same()
        => Assert.Equal(ChangeKind.Unchanged,
            DiffEngine.Classify(new FileEntry("a", 1, 1, "H1"), new FileEntry("a", 1, 9, "H1")));

    [Fact]
    public void Diff_only_reports_changes()
    {
        var baseSnap = Snap(("a", "H1", 1), ("b", "H2", 1));
        var cur = Snap(("a", "H1", 1), ("b", "H2b", 2), ("c", "H3", 3)); // b sửa, c thêm, a giữ
        var diff = DiffEngine.Diff(baseSnap, cur);

        Assert.False(diff.ContainsKey("a"));
        Assert.Equal(ChangeKind.Modified, diff["b"]);
        Assert.Equal(ChangeKind.Added, diff["c"]);
        Assert.Equal(2, diff.Count);
    }
}
