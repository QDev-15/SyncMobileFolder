using SyncMobile.Core.Diff;
using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Models;
using SyncMobile.Core.Protocol;
using SyncMobile.Core.Security;
using SyncMobile.Core.Sync;

// SyncMobile CLI — chạy lõi đồng bộ trên folder thật.
//   syncmobile serve <folder>   đóng vai PC
//   syncmobile sync  <folder>   đóng vai điện thoại
//   syncmobile scan  <folder>

static string Arg(string[] a, string key, string dflt)
{
    var i = Array.IndexOf(a, key);
    return i >= 0 && i + 1 < a.Length ? a[i + 1] : dflt;
}

if (args.Length < 2)
{
    Console.WriteLine("""
    SyncMobile CLI
      serve <folder> [--port 45500] [--name TÊN] [--host IP] [--answer yes|no]
            Đóng vai PC. In mã ghép đôi (dùng một lần, hạn 10 phút), rồi chờ điện thoại đã ghép.
            --answer: trả lời cho các thay đổi của PC chưa kịp gửi lần trước.
      sync  <folder> [--code MÃ] [--name TÊN] [--watch GIÂY]
            Đóng vai điện thoại. Lần đầu cần --code. --watch: giữ kết nối, đồng bộ hai chiều.
      (cả hai) --home THƯ_MỤC   nơi lưu khoá và danh sách máy đã ghép.
      scan  <folder>    In danh sách tệp + hash.
    """);
    return 1;
}

var command = args[0];
var folder = Path.GetFullPath(args[1]);
var name = Arg(args, "--name", Environment.MachineName);
var port = int.Parse(Arg(args, "--port", "45500"));

var home = Path.GetFullPath(Arg(args, "--home", Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SyncMobileCli")));

switch (command)
{
    case "scan":
    {
        var snap = SnapshotScanner.Scan(new PhysicalFileSystem(folder));
        foreach (var f in snap.Files.OrderBy(f => f.Path, StringComparer.Ordinal))
            Console.WriteLine($"{f.Hash[..12]}  {f.Size,10}  {f.Path}");
        Console.WriteLine($"— {snap.Count} tệp");
        return 0;
    }

    case "serve":
    {
        var phones = new PairRegistry<PairedPhone>(Path.Combine(home, "phones.json"), p => p.Id);
        var answer = Arg(args, "--answer", "");
        using var host = new PcHost(LoadKey(home), name, phones, port);
        host.Paired += p => Console.WriteLine($"[serve] Đã ghép '{p.Name}' → {p.Folder}");
        host.Connected += p =>
        {
            Console.WriteLine($"[serve] '{p.Name}' đã nối.");
            if (answer != "") host.StoreFor(p).Answer(answer == "yes");
        };
        host.Disconnected += p =>
        {
            Console.WriteLine($"[serve] '{p.Name}' đã ngắt.");
            foreach (var f in host.StoreFor(p).LoadJournal().Pending.Keys)
                Console.WriteLine($"  ? PC đổi '{f}' nhưng chưa sang điện thoại");
        };
        host.Start();
        Console.WriteLine(host.OpenPairing(folder, [Arg(args, "--host", "127.0.0.1")], TimeSpan.FromMinutes(10)));
        Thread.Sleep(Timeout.Infinite);
        return 0;
    }

    case "sync":
    {
        var pcs = new PairRegistry<PairedPc>(Path.Combine(home, "pcs.json"), p => p.Id);
        var link = new PhoneLink(LoadKey(home), name);
        var code = Arg(args, "--code", "");
        if (code != "")
        {
            var offer = PairingOffer.TryParse(code);
            if (offer is null) { Console.WriteLine("Mã ghép đôi không đúng."); return 1; }
            pcs.Set(link.Pair(offer, folder));
        }
        var pc = pcs.All.FirstOrDefault(p => p.Folder == folder);
        if (pc is null) { Console.WriteLine("Folder này chưa ghép với PC nào. Hãy thêm --code."); return 1; }

        var watch = int.Parse(Arg(args, "--watch", "0"));
        using var stop = watch > 0 ? new CancellationTokenSource(TimeSpan.FromSeconds(watch)) : new CancellationTokenSource();
        bool first = true;
        link.Run(pc, new PhysicalFileSystem(folder), new FilePairStore(folder, pc.Id), TimeSpan.FromSeconds(1), r =>
        {
            if (first || !r.Plan.IsEmpty) Report(first ? "nối" : "đang nối", r);
            first = false;
            if (watch == 0) stop.Cancel(); // không --watch: chép một lượt rồi thoát
        }, stop.Token);
        return 0;
    }

    default:
        Console.WriteLine($"Lệnh không rõ: {command}");
        return 1;
}

// CLI chỉ để thử nghiệm: khoá nằm trong tệp thường. App dùng kho bí mật của hệ điều hành.
static DeviceKey LoadKey(string home)
{
    var path = Path.Combine(home, "device.pfx");
    if (File.Exists(path)) return DeviceKey.Import(File.ReadAllBytes(path));
    var key = DeviceKey.Create();
    Directory.CreateDirectory(home);
    File.WriteAllBytes(path, key.Export());
    return key;
}

static void Report(string phase, SyncResult r)
{
    Console.WriteLine($"[{phase}] {r.Plan.Ops.Count} thao tác, {r.Plan.Conflicts.Count} xung đột, {r.NewBase.Count} tệp.");
    foreach (var c in r.Plan.Conflicts) Console.WriteLine($"  ⚠ Xung đột '{c.Path}': giữ cả bản '{c.ConflictPath}'");
    foreach (var s in r.Skipped) Console.WriteLine($"  – Bỏ qua '{s.Path}': {s.Reason}");
    foreach (var p in r.Plan.Held) Console.WriteLine($"  ? Chờ trả lời: '{p}'");
    foreach (var p in r.Plan.ReplacedOnPc) Console.WriteLine($"  – '{p}' trên PC khác bất thường, đã vào thùng rác PC");
}
