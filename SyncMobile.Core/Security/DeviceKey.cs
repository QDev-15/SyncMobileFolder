using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SyncMobile.Core.Security;

/// <summary>
/// Danh tính của một máy: khoá riêng + chứng chỉ tự ký. <see cref="Id"/> là vân tay chứng chỉ, nên máy
/// khác không thể mạo nhận Id này nếu không có khoá riêng.
/// </summary>
public sealed class DeviceKey : IDisposable
{
    private DeviceKey(X509Certificate2 certificate)
    {
        Certificate = certificate;
        Id = IdOf(certificate);
    }

    public X509Certificate2 Certificate { get; }
    public string Id { get; }

    public static DeviceKey Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=SyncMobile", key, HashAlgorithmName.SHA256);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(50));
        // Nạp lại từ PFX: TLS của Windows không dùng được khoá chỉ nằm trong RAM.
        return Import(cert.Export(X509ContentType.Pfx));
    }

    public static DeviceKey Import(byte[] pfx)
        => new(X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.Exportable));

    /// <summary>Chứa khoá riêng: chỉ lưu vào kho bí mật của hệ điều hành.</summary>
    public byte[] Export() => Certificate.Export(X509ContentType.Pfx);

    public static string IdOf(X509Certificate certificate) => Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));

    public void Dispose() => Certificate.Dispose();
}
