using System.Diagnostics;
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
    private const long BigFile = 1 << 20;
    private static readonly TimeSpan ReportEvery = TimeSpan.FromMilliseconds(200);

    private PeerInfo? _info;
    private bool _reportOff;
    private long _reportedAt;
    private SyncPhase? _reported;

    private readonly Lock _wire = new(); // giữ trong suốt một cặp hỏi - đáp
    private bool _ended;

    public SyncClient(Stream stream) { _stream = stream; }

    public PeerInfo Info => _info ?? throw new InvalidOperationException("Chưa chào hỏi (Hello).");

    private byte[] Call(byte op, byte[]? payload = null)
    {
        var (rop, data) = Exchange(op, payload ?? []);
        return rop switch
        {
            Op.Ok => data,
            Op.NotPaired => throw new NotPairedException(),
            Op.FileErr => throw new SyncFileException(Encoding.UTF8.GetString(data)),
            _ => throw new IOException("Lỗi từ thiết bị kia: " + Encoding.UTF8.GetString(data)),
        };
    }

    private (byte Op, byte[] Data) Exchange(byte op, byte[] payload)
    {
        lock (_wire)
        {
            if (_ended) throw new OperationCanceledException("Phiên đã được dừng.");
            _ended = op == Op.Bye;
            Frame.Write(_stream, op, payload);
            return Frame.Read(_stream);
        }
    }

    /// <summary>
    /// Dừng giữa chừng, gọi từ luồng khác: chờ tệp đang truyền xong rồi chào PC, để PC biết đây là chủ động
    /// ngắt chứ không phải mất kết nối. Quá thời gian chờ thì thôi, bên gọi tự cắt.
    /// </summary>
    public void EndEarly(TimeSpan wait)
    {
        if (!_wire.TryEnter(wait)) return;
        try
        {
            if (_ended) return;
            if (_stream.CanTimeout) _stream.ReadTimeout = _stream.WriteTimeout = (int)wait.TotalMilliseconds;
            Exchange(Op.Bye, []);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // Đường truyền đã hỏng: PC sẽ coi là mất kết nối.
        }
        finally { _wire.Exit(); }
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

    /// <summary>
    /// Báo tiến độ cho PC. Nhiều tệp nhỏ thì chỉ báo vài lần mỗi giây để không làm chậm việc chép;
    /// đổi giai đoạn hoặc sắp chép tệp lớn thì luôn báo.
    /// </summary>
    public void Report(SyncProgress p)
    {
        if (_reportOff) return;
        if (p.Phase == _reported && p.Size < BigFile && Stopwatch.GetElapsedTime(_reportedAt) < ReportEvery) return;
        if (Exchange(Op.Progress, JsonSerializer.SerializeToUtf8Bytes(p)).Op != Op.Ok) _reportOff = true;
        (_reported, _reportedAt) = (p.Phase, Stopwatch.GetTimestamp());
    }

    public void Bye() => Call(Op.Bye);
}
