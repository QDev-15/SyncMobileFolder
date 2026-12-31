using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Models;

namespace SyncMobile.Core.Sync;

/// <summary>
/// Gộp hai chiều MỘT lượt giữa hai folder trên cùng máy, không có vai điện thoại/PC.
/// Phiên thật giữa điện thoại và PC dùng <see cref="SyncSession"/>.
/// </summary>
public static class SyncRunner
{
    public static SyncResult Run(IFileSystem local, IFileSystem remote, FolderSnapshot baseSnap,
                                 string localDevice, string remoteDevice)
    {
        var l = new LocalEndpoint(local, new PeerInfo(localDevice, localDevice, DeviceKind.Unknown), new MemoryPairStore());
        var r = new LocalEndpoint(remote, new PeerInfo(remoteDevice, remoteDevice, DeviceKind.Unknown), new MemoryPairStore());
        var localSnap = l.Scan();
        var remoteSnap = r.Scan();

        var plan = new SyncPlanner().Plan(baseSnap, localSnap, remoteSnap, localDevice, remoteDevice);
        var (newBase, skipped) = new SyncExecutor(l, r, baseSnap, localSnap, remoteSnap).Apply(plan);
        return new SyncResult { NewBase = newBase, Plan = plan, Skipped = skipped };
    }
}
