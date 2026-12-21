using MektupApp.Application.Seo;

namespace MektupApp.Web.Infrastructure;

/// <summary>
/// /uygulama adresi (ana sayfadaki QR kod): telefonu kendi mağazasına yönlendirir. QR görseli
/// (wwwroot/img/qr-uygulama.svg) bu sabit adresi taşır; mağaza bağlantıları Yönetim → SEO'dan değişse de yenilenmez.
/// </summary>
public static class AppStoreLink
{
    /// <summary>Cihazın mağaza adresi; tanımlı değilse ya da cihaz telefon değilse null (ana sayfaya gidilir).</summary>
    public static string? For(string? userAgent, SeoSnapshot seo)
    {
        if (string.IsNullOrEmpty(userAgent)) return null;
        bool Has(string text) => userAgent.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (Has("iPhone") || Has("iPad") || Has("iPod")) return seo.AppStoreUrl;
        return Has("Android") ? seo.PlayStoreUrl : null;
    }
}
