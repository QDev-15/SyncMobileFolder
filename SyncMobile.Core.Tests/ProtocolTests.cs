using SyncMobile.Core.Protocol;
using Xunit;
using static SyncMobile.Core.Tests.TestHelpers;

namespace SyncMobile.Core.Tests;

public class ProtocolTests
{
    [Fact]
    public void Snapshot_json_round_trips()
    {
        var snap = Snap(("a/b.txt", "HASH1", 111), ("c.dat", "HASH2", 222));
        var back = SnapshotJson.Deserialize(SnapshotJson.Serialize(snap));

        Assert.Equal(2, back.Count);
        Assert.Equal("HASH1", back.Get("a/b.txt")!.Hash);
        Assert.Equal(222, back.Get("c.dat")!.ModifiedUnixMs);
    }

    [Fact]
    public void Payload_round_trips_string_then_bytes()
    {
        var bytes = new byte[] { 1, 2, 3, 250, 0, 9 };
        var data = new PayloadWriter().String("ảnh/đẹp.png").Bytes(bytes).ToArray();

        var reader = new PayloadReader(data);
        Assert.Equal("ảnh/đẹp.png", reader.String());
        Assert.Equal(bytes, reader.Rest());
    }

    [Fact]
    public void Frame_round_trips_over_stream()
    {
        using var ms = new MemoryStream();
        Frame.Write(ms, Op.Manifest, new byte[] { 10, 20, 30 });
        ms.Position = 0;
        var (op, payload) = Frame.Read(ms);
        Assert.Equal(Op.Manifest, op);
        Assert.Equal(new byte[] { 10, 20, 30 }, payload);
    }

    [Fact]
    public void Lan_beacon_encode_decode()
    {
        var beacon = new PeerBeacon("QUYNH-PC", 50123, "ABCDEF");
        var back = LanDiscovery.TryDecode(LanDiscovery.Encode(beacon));
        Assert.Equal(beacon, back);
    }

    [Fact]
    public void Lan_decode_rejects_foreign_packet()
        => Assert.Null(LanDiscovery.TryDecode(System.Text.Encoding.UTF8.GetBytes("HELLO|x|1|y")));

    [Fact]
    public void Pairing_offer_round_trips()
    {
        var o = new PairingOffer("Máy & của=tôi", new string('A', 64), ["192.168.1.2", "10.0.0.5"], 45500, new string('B', 32));
        var back = PairingOffer.TryParse(o.ToString())!;
        Assert.Equal(o.ToString(), back.ToString());
        Assert.Equal(o.PcName, back.PcName);
        Assert.Equal(o.Hosts, back.Hosts);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://example.com")]
    [InlineData("syncmobile://pair?")]
    [InlineData("syncmobile://pair?v=1&h=1.2.3.4&p=99999&f=x&t=y")]
    public void Foreign_qr_is_rejected(string? text) => Assert.Null(PairingOffer.TryParse(text));
}
