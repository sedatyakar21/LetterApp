using MektupApp.Application.Seo;

namespace MektupApp.Web.Infrastructure;

/// <summary>Ziyaretçinin cihazı (mağaza seçimi için).</summary>
public enum MobilePlatform { Other, Ios, Android }

/// <summary>
/// /uygulama adresi (ana sayfadaki QR kod): telefonu kendi mağazasına yönlendirir. QR görseli
/// (wwwroot/img/qr-uygulama.svg) bu sabit adresi taşır; mağaza bağlantıları Yönetim → SEO'dan değişse de yenilenmez.
/// /indir sayfası da cihazın mağazasını öne almak ve reklam kaynağını Google Play'e taşımak için kullanır.
/// </summary>
public static class AppStoreLink
{
    public static MobilePlatform PlatformOf(string? userAgent)
    {
        if (string.IsNullOrEmpty(userAgent)) return MobilePlatform.Other;
        bool Has(string text) => userAgent.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (Has("iPhone") || Has("iPad") || Has("iPod")) return MobilePlatform.Ios;
        return Has("Android") ? MobilePlatform.Android : MobilePlatform.Other;
    }

    /// <summary>Cihazın mağaza adresi; tanımlı değilse ya da cihaz telefon değilse null (ana sayfaya gidilir).</summary>
    public static string? For(string? userAgent, SeoSnapshot seo) => PlatformOf(userAgent) switch
    {
        MobilePlatform.Ios => seo.AppStoreUrl,
        MobilePlatform.Android => seo.PlayStoreUrl,
        _ => null
    };

    /// <summary>
    /// Reklam kaynağını (ör. /indir?utm_source=instagram&amp;utm_campaign=yilbasi) Google Play adresine "referrer" olarak ekler;
    /// Play Console → Kullanıcı edinme raporunda kaynak bazında indirme sayısı görünür. Kaynak yoksa adres aynen döner.
    /// </summary>
    public static string? WithCampaign(string? playStoreUrl, string? source, string? campaign)
    {
        if (playStoreUrl is null || Clean(source) is not { } src) return playStoreUrl;
        var referrer = $"utm_source={src}&utm_medium={(src == "qr" ? "qr" : "social")}"
            + (Clean(campaign) is { } c ? $"&utm_campaign={c}" : "");
        var separator = playStoreUrl.Contains('?') ? '&' : '?';
        return $"{playStoreUrl}{separator}referrer={Uri.EscapeDataString(referrer)}";
    }

    /// <summary>Yalnızca küçük harf, rakam, tire ve alt çizgi; en fazla 40 karakter (adrese güvenle eklenir).</summary>
    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var chars = value.Trim().ToLowerInvariant()
            .Where(ch => ch is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_')
            .Take(40).ToArray();
        return chars.Length == 0 ? null : new string(chars);
    }
}
