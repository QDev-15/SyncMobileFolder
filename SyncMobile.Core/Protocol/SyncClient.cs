using System.Text;
using System.Text.Json;
using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Models;
using SyncMobile.Core.Sync;

namespace SyncMobile.Core.Protocol;

/// <summary>
/// Đầu bên kia của phiên, gọi qua TCP tới SyncServer (một yêu cầu một lúc). Phải <see cref="Hello"/> trước.
/// Mất kết nối ném IOException và dừng cả phiên.
/// </summary>
public sealed class SyncClient : ISyncEndpoint
{
    private readonly Stream _stream;
    private PeerInfo? _info;

    public SyncClient(Stream stream) { _stream = stream; }

    public PeerInfo Info => _info ?? throw new InvalidOperationException("Chưa chào hỏi (Hello).");

    private byte[] Call(byte op, byte[]? payload = null)
    {
        Frame.Write(_stream, op, payload ?? []);
        var (rop, data) = Frame.Read(_stream);
        return rop switch
        {
            Op.Ok => data,
            Op.NotPaired => throw new NotPairedException(),
            Op.FileErr => throw new SyncFileException(Encoding.UTF8.GetString(data)),
            _ => throw new IOException("Lỗi từ thiết bị kia: " + Encoding.UTF8.GetString(data)),
        };
    }

    /// <param name="verifiedId">Id bên kia đã được TLS xác minh; không tin Id do bên kia tự khai.</param>
    public PeerInfo Hello(PeerInfo me, string verifiedId)
        => _info = (JsonSerializer.Deserialize<PeerInfo>(Call(Op.Hello, JsonSerializer.SerializeToUtf8Bytes(me)))
                    ?? throw new IOException("Thiết bị kia trả lời không hợp lệ.")) with { Id = verifiedId };

    public PairState Open()
    {
        var dto = JsonSerializer.Deserialize<PairStateDto>(Call(Op.Open))!;
        return new PairState(dto.FolderId, SnapshotJson.Deserialize(dto.Base), dto.Journal);
    }

    internal sealed record PairStateDto(string? FolderId, byte[] Base, PcJournal Journal);

    public FolderSnapshot Scan() => SnapshotJson.Deserialize(Call(Op.Manifest));

    public byte[] Read(string path) => Call(Op.Read, Encoding.UTF8.GetBytes(path));

    public void Write(string path, byte[] data, FileStat? expected)
    {
        if (data.Length > Frame.MaxFile) throw new SyncFileException($"Tệp '{path}' lớn quá, chưa hỗ trợ.");
        Call(Op.Write, new PayloadWriter().String(path).Stat(expected).Bytes(data).ToArray());
    }

    public void Delete(string path, FileStat expected) => Call(Op.Delete, new PayloadWriter().String(path).Stat(expected).ToArray());

    public void Move(string from, string to, FileStat expected)
        => Call(Op.Move, new PayloadWriter().String(from).String(to).Stat(expected).ToArray());

    public void MarkPaired(string folderId) => Call(Op.MarkPaired, Encoding.UTF8.GetBytes(folderId));
    public IReadOnlyDictionary<string, bool?> GetPending() => JsonSerializer.Deserialize<Dictionary<string, bool?>>(Call(Op.GetPending))!;
    public void SetPending(IReadOnlyCollection<string> paths) => Call(Op.SetPending, JsonSerializer.SerializeToUtf8Bytes(paths));
    public void SetSessionOpen(bool open) => Call(Op.SessionOpen, [open ? (byte)1 : (byte)0]);
    public void Commit(FolderSnapshot newBase) => Call(Op.Commit, SnapshotJson.Serialize(newBase));

    public void Bye() => Call(Op.Bye);
}
