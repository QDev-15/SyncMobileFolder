using System.Buffers.Binary;

namespace SyncMobile.Core.Protocol;

/// <summary>
/// Đóng khung bản tin trên một luồng tin cậy (TCP): [4 byte độ dài tổng BE][1 byte op][payload].
/// Độ dài tổng = 1 + độ dài payload.
/// </summary>
public static class Frame
{
    public const int MaxFrame = 256 * 1024 * 1024; // 256 MB/khung (chặn payload lỗi)

    /// <summary>Tệp lớn hơn mức này chưa gửi được (sẽ truyền từng phần ở đợt sau): bỏ qua và báo.</summary>
    public const int MaxFile = 250 * 1024 * 1024;

    public static void Write(Stream s, byte op, ReadOnlySpan<byte> payload)
    {
        Span<byte> header = stackalloc byte[5];
        BinaryPrimitives.WriteInt32BigEndian(header, payload.Length + 1);
        header[4] = op;
        s.Write(header);
        if (payload.Length > 0) s.Write(payload);
        s.Flush();
    }

    public static (byte Op, byte[] Payload) Read(Stream s, int maxPayload = MaxFrame)
    {
        Span<byte> header = stackalloc byte[5];
        s.ReadExactly(header);
        int total = BinaryPrimitives.ReadInt32BigEndian(header);
        int len = total - 1;
        byte op = header[4];
        if (len < 0 || len > maxPayload) throw new IOException($"Khung dữ liệu không hợp lệ ({len}).");
        var payload = len == 0 ? Array.Empty<byte>() : new byte[len];
        if (len > 0) s.ReadExactly(payload);
        return (op, payload);
    }
}

/// <summary>Mã lệnh của giao thức đồng bộ.</summary>
public static class Op
{
    public const byte Ok = 0;
    public const byte Hello = 1;
    public const byte Manifest = 2;
    public const byte Read = 3;
    public const byte Write = 4;
    public const byte Delete = 5;
    public const byte Move = 6;
    public const byte Commit = 7;
    public const byte Bye = 8;
    public const byte Open = 9;
    public const byte MarkPaired = 10;
    public const byte GetPending = 11;
    public const byte SetPending = 12;
    public const byte SessionOpen = 13;
    public const byte Pair = 14;
    /// <summary>Điện thoại báo tiến độ để PC hiện cùng con số. PC bản cũ không hiểu: bỏ qua, không phải lỗi.</summary>
    public const byte Progress = 15;
    /// <summary>Máy này chưa ghép với PC.</summary>
    public const byte NotPaired = 0xFD;
    /// <summary>Lỗi của riêng một tệp: bên gọi bỏ qua tệp đó và làm tiếp.</summary>
    public const byte FileErr = 0xFE;
    /// <summary>Lỗi phải dừng cả phiên.</summary>
    public const byte Err = 0xFF;
}
