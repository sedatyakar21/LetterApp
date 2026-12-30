namespace MektupApp.Web.Infrastructure;

/// <summary>
/// Site bağlantılarının telefonda uygulamada açılması (Android App Links / iOS Universal Links), appsettings → "AppLinks".
/// Değerler gizli değildir; ortam değişkeniyle de verilebilir (AppLinks__AndroidSha256Fingerprints__0, AppLinks__IosTeamId).
/// Bir platformun bilgisi boşsa o platformun doğrulama dosyası 404 döner ve bağlantılar tarayıcıda açılmaya devam eder.
/// </summary>
public sealed class AppLinksOptions
{
    public const string Section = "AppLinks";

    /// <summary>Uygulamada açılan adresler (sonundaki * altındaki her şeyi kapsar).</summary>
    public static readonly string[] Paths = ["/mektup/*"];

    public string AndroidPackageName { get; set; } = "com.bimektubum.bimektubum";

    /// <summary>
    /// Google Play Console → Uygulama bütünlüğü → Uygulama imzalama sayfasındaki "Uygulama imzalama anahtarı sertifikası"
    /// SHA-256 parmak izi (AA:BB:… biçiminde). Elle dağıtılan APK için yükleme anahtarının parmak izi de eklenebilir.
    /// Kodda Play Console'daki parmak izleri hazır gelir; ayar dosyasında verilenler bunlara eklenir (aynı değer iki kez
    /// yazılmaz).
    /// </summary>
    public List<string> AndroidSha256Fingerprints { get; set; } =
    [
        // Uygulama imzalama anahtarı (klasik, güncel)
        "7C:CE:9E:12:24:9B:59:42:EA:5C:9D:2C:39:60:11:AA:26:13:9C:5E:D7:E0:69:B0:0B:8B:00:29:90:38:94:36",
        // Play Console'daki diğer anahtar
        "8C:29:CA:4E:BE:A2:8A:00:35:C5:CB:8B:96:AA:B5:56:F2:3F:7D:52:6A:5C:19:F6:31:BA:56:92:77:36:EF:AC"
    ];

    /// <summary>Apple Developer hesabının Team ID'si (10 karakter).</summary>
    public string? IosTeamId { get; set; } = "VV7246982A";

    public string IosBundleId { get; set; } = "com.bimektubum.bimektubum";

    public IReadOnlyList<string> ValidFingerprints => AndroidSha256Fingerprints
        .Select(f => f.Trim().ToUpperInvariant()).Where(f => f.Length > 0).Distinct().ToList();

    public string? IosAppId => string.IsNullOrWhiteSpace(IosTeamId) ? null : $"{IosTeamId.Trim()}.{IosBundleId}";
}
