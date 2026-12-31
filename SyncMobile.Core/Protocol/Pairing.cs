using System.Security.Cryptography;
using System.Text;

namespace SyncMobile.Core.Protocol;

/// <summary>
/// Nội dung mã QR trên PC: địa chỉ, vân tay PC (để điện thoại không nối nhầm máy giả) và mã bí mật dùng
/// một lần (để PC biết đúng là chiếc điện thoại vừa quét).
/// </summary>
public sealed record PairingOffer(string PcName, string PcId, IReadOnlyList<string> Hosts, int Port, string Token)
{
    private const string Prefix = "syncmobile://pair?";

    public override string ToString()
        => $"{Prefix}v=1&h={string.Join(',', Hosts)}&p={Port}&f={PcId}&t={Token}&n={Uri.EscapeDataString(PcName)}";

    public static PairingOffer? TryParse(string? text)
    {
        text = text?.Trim();
        if (text is null || !text.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        var map = new Dictionary<string, string>();
        foreach (var part in text[Prefix.Length..].Split('&'))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2) map[kv[0]] = kv[1];
        }
        if (map.GetValueOrDefault("v") != "1") return null;
        var hosts = map.GetValueOrDefault("h", "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (hosts.Length == 0 || !int.TryParse(map.GetValueOrDefault("p"), out var port) || port is < 1 or > 65535) return null;
        if (map.GetValueOrDefault("f") is not { Length: 64 } id || map.GetValueOrDefault("t") is not { Length: 32 } token) return null;
        return new PairingOffer(Uri.UnescapeDataString(map.GetValueOrDefault("n", "PC")), id, hosts, port, token);
    }
}

/// <summary>Mã ghép đôi đang hiện trên PC: dùng một lần, có hạn.</summary>
public sealed class PairingTicket(string folder, TimeSpan validFor)
{
    private readonly DateTime _expires = DateTime.UtcNow + validFor;
    private int _used;

    /// <summary>Folder người dùng đã chọn trên PC trước khi hiện mã.</summary>
    public string Folder { get; } = folder;
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public bool TryUse(string token)
        => DateTime.UtcNow < _expires
           && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(Token))
           && Interlocked.Exchange(ref _used, 1) == 0;
}
