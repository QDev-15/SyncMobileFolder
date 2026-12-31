using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Diff;
using SyncMobile.Core.Models;
using Xunit;

namespace SyncMobile.Core.Tests;

internal static class TestHelpers
{
    /// <summary>Dựng snapshot từ bộ (path, hash, mtime) — để test Planner mà không cần fs thật.</summary>
    public static FolderSnapshot Snap(params (string path, string hash, long mtime)[] files)
        => new(files.Select(f => new FileEntry(f.path, f.hash.Length, f.mtime, f.hash)));

    public static FolderSnapshot Empty() => new();

    /// <summary>Hai folder đã hội tụ: cùng tập path và cùng hash nội dung.</summary>
    public static void AssertConverged(IFileSystem a, IFileSystem b)
    {
        var sa = SnapshotScanner.Scan(a);
        var sb = SnapshotScanner.Scan(b);
        var pa = sa.Files.ToDictionary(f => f.Path, f => f.Hash, StringComparer.Ordinal);
        var pb = sb.Files.ToDictionary(f => f.Path, f => f.Hash, StringComparer.Ordinal);
        Assert.Equal(pa.Count, pb.Count);
        foreach (var kv in pa)
        {
            Assert.True(pb.ContainsKey(kv.Key), $"Thiếu tệp '{kv.Key}' ở folder còn lại.");
            Assert.Equal(kv.Value, pb[kv.Key]);
        }
    }
}
