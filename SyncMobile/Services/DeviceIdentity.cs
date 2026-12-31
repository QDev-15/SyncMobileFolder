using Microsoft.Maui.Devices;
using Microsoft.Maui.Storage;
using SyncMobile.Core.Security;

namespace SyncMobile.Services;

/// <summary>Danh tính thiết bị: tên hiển thị (sửa được) và khoá riêng (vân tay khoá = id).</summary>
public sealed class DeviceIdentity
{
    public string DeviceName { get; private set; }
    private readonly SemaphoreSlim _gate = new(1);
    private DeviceKey? _key;

    public DeviceIdentity()
    {
        DeviceName = Preferences.Default.Get("device_name", DeviceInfo.Current.Name);
        if (string.IsNullOrWhiteSpace(DeviceName)) DeviceName = "Thiết bị của tôi";
    }

    /// <summary>Khoá của máy này, nằm trong kho bí mật của hệ điều hành (Keystore / DPAPI).</summary>
    public async Task<DeviceKey> GetKeyAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_key is not null) return _key;
            if (await SecureStorage.Default.GetAsync("device_key") is { Length: > 0 } saved)
                return _key = DeviceKey.Import(Convert.FromBase64String(saved));
            var key = DeviceKey.Create();
            await SecureStorage.Default.SetAsync("device_key", Convert.ToBase64String(key.Export()));
            return _key = key;
        }
        finally { _gate.Release(); }
    }

    public void SetName(string name)
    {
        DeviceName = name;
        Preferences.Default.Set("device_name", name);
    }
}
