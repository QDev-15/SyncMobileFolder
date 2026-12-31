namespace SyncMobile.ViewModels;

/// <summary>Một dòng trong "Hoạt động gần đây".</summary>
public sealed record ActivityItem(string Icon, string Before, string File, string After, string Time);
