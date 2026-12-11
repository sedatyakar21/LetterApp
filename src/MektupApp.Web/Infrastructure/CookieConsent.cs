namespace MektupApp.Web.Infrastructure;

/// <param name="Name">Çerez / tarayıcı kaydı adı.</param>
public sealed record CookieInfo(string Name, string Purpose, string Duration, string Provider = "BiMektubum (birinci taraf)");

/// <param name="Required">Zorunlu: sitenin çalışması için gereklidir, kapatılamaz ve rıza gerektirmez.</param>
public sealed record CookieCategory(string Key, string Title, string Description, bool Required, IReadOnlyList<CookieInfo> Cookies);

/// <summary>
/// Ziyaretçinin çerez tercihi (KVKK: zorunlu olmayanlar yalnızca açık rızayla). Seçim yapılmadıkça yalnızca zorunlular kullanılır.
/// Yeni bir çerez (ör. analitik) eklenecekse <see cref="Categories"/>'e yazılmalı, <see cref="Version"/> artırılmalı
/// (herkese yeniden sorulur) ve kod yalnızca <see cref="Allows"/> / tarayıcıda <c>bmCookies.allows("anahtar")</c> ile çalıştırılmalıdır.
/// </summary>
public sealed class CookieConsent
{
    public const string CookieName = "bm-consent";
    /// <summary>Kategoriler veya amaçlar değişince artırılır; eski tercihler geçersiz olur.</summary>
    /// <remarks>2: "Harici içerik" (Google Haritalar) kategorisi eklendi.</remarks>
    public const int Version = 2;
    /// <summary>Tercih bu süre sonunda yeniden sorulur.</summary>
    public const int MaxAgeDays = 180;
    public const string Functional = "functional";
    /// <summary>Üçüncü taraf gömülü içerik (İletişim sayfasındaki Google haritası).</summary>
    public const string External = "external";

    public static readonly IReadOnlyList<CookieCategory> Categories =
    [
        new("necessary", "Zorunlu çerezler",
            "Giriş, güvenlik ve sipariş adımlarının çalışması için gereklidir; kapatılamaz.", Required: true,
            [
                new(".AspNetCore.Cookies", "Giriş yaptığınızda oturumunuzu açık tutar", "Oturum (tarayıcı kapanınca silinir)"),
                new(".AspNetCore.Antiforgery.*", "Formları sahte isteklere karşı korur", "Oturum"),
                new(".AspNetCore.Mvc.CookieTempDataProvider", "İşlem sonucu mesajını bir sonraki sayfada gösterir", "Oturum (gösterilince silinir)"),
                new("BiMektup.External, .AspNetCore.Correlation.*", "Google ile giriş / kayıt sırasında güvenli dönüşü sağlar; yalnızca bu adımda oluşur", "En çok 15 dakika"),
                new(CookieName, "Çerez tercihinizi hatırlar", $"{MaxAgeDays} gün")
            ]),
        new(Functional, "İşlevsel çerezler",
            "Tercihlerinizi hatırlar. İzin vermezseniz site çalışır; yalnızca bu tercihler tarayıcı kapanınca sıfırlanır.", Required: false,
            [
                new(".AspNetCore.Cookies (kalıcı)", "Tarayıcıyı kapatsanız da girişinizi hatırlar", "14 gün"),
                new("bm-theme (yerel depolama)", "Açık / koyu görünüm seçiminizi hatırlar", "Siz silene kadar")
            ]),
        new(External, "Harici içerik (Google Haritalar)",
            "İletişim sayfasındaki haritanın kendiliğinden açılmasını sağlar. Harita Google tarafından sunulur; açıldığında IP adresiniz ve tarayıcı bilgileriniz Google'a iletilir ve yurt dışında işlenebilir. İzin vermezseniz harita yalnızca \"Haritayı göster\" düğmesine bastığınızda açılır.", Required: false,
            [
                new("NID, AEC ve benzeri Google çerezleri", "Haritanın gösterilmesi, güvenlik ve Google tercihleri", "Google belirler (en çok 13 ay)", "Google (üçüncü taraf)")
            ])
    ];

    private readonly HashSet<string> _allowed;
    private CookieConsent(HashSet<string> allowed) => _allowed = allowed;

    public bool Allows(string category) => _allowed.Contains(category);

    /// <summary>
    /// Çerez değeri: "2:functional.external" (izin verilen isteğe bağlı kategoriler, noktayla). Virgül çerez değerinde
    /// geçersizdir (ASP.NET Core öyle bir çerezi hiç okumaz); yine de gelirse ayırıcı sayılır. Geçersiz / eski sürüm: null.
    /// </summary>
    public static CookieConsent? Parse(string? value)
    {
        var parts = (value ?? "").Split(':', 2);
        if (parts.Length != 2 || parts[0] != Version.ToString(System.Globalization.CultureInfo.InvariantCulture)) return null;
        var optional = Categories.Where(c => !c.Required).Select(c => c.Key).ToHashSet();
        return new CookieConsent(parts[1].Split(['.', ','], StringSplitOptions.RemoveEmptyEntries).Where(optional.Contains).ToHashSet());
    }

    /// <summary>Henüz seçim yapılmadıysa null.</summary>
    public static CookieConsent? From(HttpRequest request) => Parse(request.Cookies[CookieName]);

    /// <summary>Açık izin yoksa false (seçim yapılmamış olması izin sayılmaz).</summary>
    public static bool IsAllowed(HttpRequest request, string category) => From(request)?.Allows(category) == true;
}
