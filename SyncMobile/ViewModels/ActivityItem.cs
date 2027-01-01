namespace SyncMobile.ViewModels;

/// <summary>Một dòng trong "Hoạt động gần đây".</summary>
public sealed record ActivityItem(string Icon, string Before, string File, string After, string Time)
{
    private readonly long _born = Environment.TickCount64;

    /// <summary>Vừa xảy ra: cho trượt vào danh sách.</summary>
    public bool IsNew => Environment.TickCount64 - _born < 1500;
}
