using System.Buffers.Binary;
using System.Text;
using SyncMobile.Core.Abstractions;

namespace SyncMobile.Core.Protocol;

/// <summary>Ghi payload: chuỗi (4 byte độ dài BE + UTF-8) và byte thô.</summary>
public sealed class PayloadWriter
{
    private readonly MemoryStream _ms = new();

    public PayloadWriter String(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, bytes.Length);
        _ms.Write(len);
        _ms.Write(bytes);
        return this;
    }

    public PayloadWriter Bytes(byte[] value)
    {
        _ms.Write(value);
        return this;
    }

    /// <summary>Trạng thái tệp lúc quét; null = tệp phải chưa tồn tại.</summary>
    public PayloadWriter Stat(FileStat? stat)
    {
        Span<byte> b = stackalloc byte[17];
        b[0] = stat is null ? (byte)0 : (byte)1;
        BinaryPrimitives.WriteInt64BigEndian(b[1..], stat?.Size ?? 0);
        BinaryPrimitives.WriteInt64BigEndian(b[9..], stat?.ModifiedUnixMs ?? 0);
        _ms.Write(b);
        return this;
    }

    public byte[] ToArray() => _ms.ToArray();
}

/// <summary>Đọc payload theo đúng thứ tự PayloadWriter đã ghi.</summary>
public ref struct PayloadReader
{
    private readonly byte[] _data;
    private int _pos;

    public PayloadReader(byte[] data) { _data = data; _pos = 0; }

    public string String()
    {
        int len = BinaryPrimitives.ReadInt32BigEndian(_data.AsSpan(_pos));
        _pos += 4;
        var s = Encoding.UTF8.GetString(_data, _pos, len);
        _pos += len;
        return s;
    }

    public FileStat? Stat()
    {
        var b = _data.AsSpan(_pos, 17);
        _pos += 17;
        return b[0] == 0 ? null
            : new FileStat(BinaryPrimitives.ReadInt64BigEndian(b[1..]), BinaryPrimitives.ReadInt64BigEndian(b[9..]));
    }

    public byte[] Rest()
    {
        var rest = new byte[_data.Length - _pos];
        Array.Copy(_data, _pos, rest, 0, rest.Length);
        _pos = _data.Length;
        return rest;
    }
}
