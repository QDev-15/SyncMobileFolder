namespace SyncMobile.Core.Models;

/// <summary>Loại thiết bị, dùng để chọn bên thắng khi xung đột (điện thoại được ưu tiên).</summary>
public enum DeviceKind { Unknown, Pc, Mobile }

/// <summary>Danh tính một thiết bị trong phiên. Id cố định theo máy, Name chỉ để hiển thị.</summary>
public sealed record PeerInfo(string Name, string Id, DeviceKind Kind);
