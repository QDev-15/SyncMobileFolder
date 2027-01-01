using System.Text;
using System.Text.Json;
using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Models;
using SyncMobile.Core.Sync;

namespace SyncMobile.Core.Protocol;

public enum ActivityKind { Received, Sent, Deleted, Conflict }

/// <summary>Một tệp vừa được xử lý ở phía bị động (PC), để hiện "Hoạt động gần đây".</summary>
public sealed record FileActivity(ActivityKind Kind, string Path);

/// <summary>
/// Phía BỊ ĐỘNG của một phiên: phục vụ folder trên máy này cho SyncClient bên kia qua một luồng (TCP).
/// Trên PC, hết phiên (kể cả mất mạng) thì tự ghi lại những thay đổi chưa kịp gửi.
/// </summary>
public sealed class SyncServer
{
    private readonly IFileSystem _fs;
    private readonly PeerInfo _me;
    private readonly Func<PeerInfo, PairStore> _storeFor;
    private readonly Action<FileActivity>? _onActivity;
    private readonly Action<SyncProgress>? _onProgress;

    /// <param name="storeFor">Trả về trạng thái riêng của cặp ghép với thiết bị vừa chào.</param>
    public SyncServer(IFileSystem fs, PeerInfo me, Func<PeerInfo, PairStore> storeFor, Action<FileActivity>? onActivity = null, Action<SyncProgress>? onProgress = null)
    {
        _onProgress = onProgress;
        _onActivity = onActivity;
        _fs = fs;
        _me = me;
        _storeFor = storeFor;
    }

    /// <summary>Phục vụ cho tới khi nhận Bye hoặc mất kết nối. verifiedPeerId: vân tay đã được TLS xác minh. first: lệnh đầu tiên nếu bên gọi đã đọc trước.</summary>
    /// <returns>true nếu bên kia chủ động ngắt, false nếu mất kết nối.</returns>
    public bool Serve(Stream stream, string verifiedPeerId, (byte Op, byte[] Payload)? first = null)
    {
        LocalEndpoint? local = null;
        bool reports = false;
        try
        {
            while (true)
            {
                var (op, payload) = first ?? Frame.Read(stream);
                first = null;
                byte status = Op.Ok;
                byte[] reply;
                try
                {
                    if (op == Op.Hello)
                    {
                        var peer = JsonSerializer.Deserialize<PeerInfo>(payload)! with { Id = verifiedPeerId };
                        local = new LocalEndpoint(_fs, _me, _storeFor(peer));
                        reply = JsonSerializer.SerializeToUtf8Bytes(_me);
                    }
                    else if (op == Op.Progress)
                    {
                        var p = JsonSerializer.Deserialize<SyncProgress>(payload)!;
                        reports = true;
                        _onProgress?.Invoke(p);
                        reply = [];
                    }
                    else
                    {
                        reply = Handle(local ?? throw new InvalidOperationException("Chưa chào hỏi."), op, payload);
                    }
                }
                catch (Exception ex)
                {
                    status = ex is SyncFileException ? Op.FileErr : Op.Err;
                    reply = Encoding.UTF8.GetBytes(ex.Message);
                }
                Frame.Write(stream, status, reply);
                if (status == Op.Ok && ActivityOf(op) is { } kind) _onActivity?.Invoke(new FileActivity(kind, PathOf(op, payload)));
                // Điện thoại bản cũ không báo tiến độ: chốt xong một lượt nghĩa là hai bên đã khớp.
                if (op == Op.Commit && status == Op.Ok && !reports) _onProgress?.Invoke(new SyncProgress(SyncPhase.Done));
                if (op == Op.Bye) return true;
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // Mất kết nối: kết thúc phiên, phần dưới ghi sổ.
            return false;
        }
        finally
        {
            try { local?.RecordUnsent(); }
            catch (Exception ex) when (ex is FolderUnavailableException or IOException or UnauthorizedAccessException)
            {
                // Không ghi được thì sổ vẫn còn dấu "phiên đang mở", lần kết nối sau sẽ tự so lại.
            }
        }
    }

    private static ActivityKind? ActivityOf(byte op) => op switch
    {
        Op.Write => ActivityKind.Received,
        Op.Read => ActivityKind.Sent,
        Op.Delete => ActivityKind.Deleted,
        Op.Move => ActivityKind.Conflict, // chỉ đổi tên khi hai bên cùng sửa một tệp
        _ => null,
    };

    private static string PathOf(byte op, byte[] payload)
        => op == Op.Read ? Encoding.UTF8.GetString(payload) : new PayloadReader(payload).String();

    private static byte[] Handle(LocalEndpoint local, byte op, byte[] payload)
    {
        var r = new PayloadReader(payload);
        switch (op)
        {
            case Op.Open:
                var s = local.Open();
                return JsonSerializer.SerializeToUtf8Bytes(new SyncClient.PairStateDto(s.FolderId, SnapshotJson.Serialize(s.Base), s.Journal));
            case Op.Manifest:
                return SnapshotJson.Serialize(local.Scan());
            case Op.Read:
                var path = Encoding.UTF8.GetString(payload);
                return local.Read(path, Frame.MaxFile);
            case Op.Write:
                local.Write(r.String(), expected: r.Stat(), data: r.Rest());
                return [];
            case Op.Delete:
                local.Delete(r.String(), r.Stat() ?? throw new InvalidDataException("Thiếu trạng thái tệp."));
                return [];
            case Op.Move:
                local.Move(r.String(), r.String(), r.Stat() ?? throw new InvalidDataException("Thiếu trạng thái tệp."));
                return [];
            case Op.MarkPaired:
                local.MarkPaired(Encoding.UTF8.GetString(payload));
                return [];
            case Op.GetPending:
                return JsonSerializer.SerializeToUtf8Bytes(local.GetPending());
            case Op.SetPending:
                local.SetPending(JsonSerializer.Deserialize<string[]>(payload)!);
                return [];
            case Op.SessionOpen:
                local.SetSessionOpen(payload[0] == 1);
                return [];
            case Op.Commit:
                local.Commit(SnapshotJson.Deserialize(payload));
                return [];
            case Op.Bye:
                return [];
            default:
                throw new InvalidOperationException("Lệnh không hỗ trợ.");
        }
    }
}
