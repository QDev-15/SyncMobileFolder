using System.Text.Json;
using SyncMobile.Core.Models;

namespace SyncMobile.Core.Protocol;

/// <summary>Chuyển FolderSnapshot ⇄ JSON để trao đổi manifest qua mạng và lưu base xuống đĩa.</summary>
public static class SnapshotJson
{
    public sealed record Dto(string Path, long Size, long ModifiedUnixMs, string Hash);

    private sealed record SnapshotDto(Dto[] Files, string[] Unreadable);

    public static byte[] Serialize(FolderSnapshot snapshot)
    {
        var dtos = snapshot.Files
            .Select(f => new Dto(f.Path, f.Size, f.ModifiedUnixMs, f.Hash))
            .OrderBy(d => d.Path, StringComparer.Ordinal)
            .ToArray();
        return JsonSerializer.SerializeToUtf8Bytes(new SnapshotDto(dtos, snapshot.Unreadable.ToArray()));
    }

    public static FolderSnapshot Deserialize(byte[] data)
    {
        var dto = JsonSerializer.Deserialize<SnapshotDto>(data) ?? throw new JsonException("Snapshot rỗng.");
        return new FolderSnapshot(dto.Files.Select(d => new FileEntry(d.Path, d.Size, d.ModifiedUnixMs, d.Hash)), dto.Unreadable);
    }
}
