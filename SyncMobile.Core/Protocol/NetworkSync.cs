using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Models;
using SyncMobile.Core.Sync;

namespace SyncMobile.Core.Protocol;

/// <summary>Mở phiên đồng bộ qua mạng từ phía chủ động.</summary>
public static class NetworkSync
{
    /// <summary>Chào hỏi rồi dựng phiên. Bên gọi tự Connect → SyncOnce… → Close → client.Bye.</summary>
    public static (SyncSession Session, LocalEndpoint Local) Start(
        IFileSystem fs, PeerInfo me, SyncClient client, string verifiedPeerId, PairStore store, string folderId,
        Action<SyncProgress>? onProgress = null)
    {
        client.Hello(me, verifiedPeerId);
        var local = new LocalEndpoint(fs, me, store);
        return (new SyncSession(local, client, folderId, onProgress), local);
    }
}
