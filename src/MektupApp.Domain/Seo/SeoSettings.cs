using MektupApp.Domain.Common;

namespace MektupApp.Domain.Seo;

/// <summary>Başlığı / açıklaması yönetim panelinden değiştirilebilen sabit sayfa.</summary>
/// <param name="Key">"Controller/Action" (ör. "Home/Index"); sayfa düzeni bu anahtarla eşleştirir.</param>
/// <param name="Path">Sayfanın adresi.</param>
/// <param name="InSitemap">Site haritasına (sitemap.xml) eklensin mi.</param>
public sealed record SeoPage(string Key, string Label, string Path, bool InSitemap = true);

/// <summary>Sayfaya özel arama motoru başlığı ve açıklaması (boş alan varsayılanı kullanır).</summary>
public sealed class SeoPageOverride
{
    private SeoPageOverride() { } // EF Core

    public SeoPageOverride(string key, string? title, string? description)
    {
        Key = Guard.Required(key, "Sayfa", 60);
        Title = Guard.Optional(title, "Sayfa başlığı", SeoSettings.TitleMax);
        Description = Guard.Optional(description, "Sayfa açıklaması", SeoSettings.DescriptionMax);
    }

    public string Key { get; private set; } = string.Empty;
    public string? Title { get; private set; }
    public string? Description { get; private set; }
}

/// <summary>Sosyal medya hesapları (Google bilgi kartı / JSON-LD "sameAs" için).</summary>
public sealed record SocialLinks
{
    public string? Instagram { get; init; }
    public string? Facebook { get; init; }
    public string? X { get; init; }
    public string? YouTube { get; init; }
    public string? TikTok { get; init; }
    public string? LinkedIn { get; init; }

    public IEnumerable<string> All() =>
        new[] { Instagram, Facebook, X, YouTube, TikTok, LinkedIn }.Where(u => !string.IsNullOrWhiteSpace(u))!;
}

/// <summary>
/// Arama motoru ve sosyal paylaşım ayarları (sistemde tek kayıt): site adı, varsayılan başlık / açıklama,
/// paylaşım görseli, arama motoru doğrulama kodları, indeksleme izni, sosyal hesaplar ve sayfa bazlı başlıklar.
/// </summary>
public sealed class SeoSettings : AggregateRoot
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000006");

    public const int TitleMax = 70;
    public const int DescriptionMax = 300;
    public const int KeywordsMax = 500;
    public const int VerificationMax = 200;
    public const int UrlMax = 300;

    /// <summary>Başlığı / açıklaması panelden yönetilebilen herkese açık sayfalar.</summary>
    public static readonly IReadOnlyList<SeoPage> Pages =
    [
        new("Home/Index", "Ana sayfa", "/"),
        new("Home/Faq", "Sıkça Sorulan Sorular", "/sss"),
        new("Home/About", "Hakkımızda", "/hakkimizda"),
        new("Home/Contact", "İletişim", "/iletisim"),
        new("Blog/Index", "Blog", "/blog"),
        new("Campaigns/Index", "Kampanyalar", "/kampanyalar"),
        new("Reviews/Index", "Müşteri Yorumları", "/yorumlar"),
        new("Tracking/Index", "Gönderi Takibi", "/takip", InSitemap: false), // giriş gerektirir
        new("Home/Counter", "Özlem Sayacı", "/sayac"),
        new("Home/Download", "Uygulamayı İndir", "/indir"),
        new("Legal/Index", "Sözleşmeler", "/sozlesmeler"),
        new("Account/Register", "Kayıt Ol", "/kayit"),
        new("Account/Login", "Giriş Yap", "/giris", InSitemap: false)
    ];

    private readonly List<SeoPageOverride> _pages = [];

    private SeoSettings() { } // EF Core

    public string SiteName { get; private set; } = "BiMektubum";
    /// <summary>Kendi açıklaması olmayan sayfaların meta description'ı.</summary>
    public string DefaultDescription { get; private set; } =
        "BiMektubum ile online mektup yazın; biz basıp zarflayalım ve kayıtlı posta ile gönderelim.";
    public string? Keywords { get; private set; }
    /// <summary>Sosyal medyada paylaşılınca görünen varsayılan görsel (dosya anahtarı).</summary>
    public string? ShareImageKey { get; private set; }

    public string? GoogleVerification { get; private set; }
    public string? BingVerification { get; private set; }
    public string? YandexVerification { get; private set; }

    /// <summary>Kapalıysa tüm sayfalar "noindex" olur ve robots.txt taramayı engeller (yayın öncesi / test sitesi).</summary>
    public bool AllowIndexing { get; private set; } = true;

    public SocialLinks Social { get; private set; } = new();

    /// <summary>Mobil uygulamanın App Store sayfası (https://apps.apple.com/...). Boşsa indirme rozeti gösterilmez.</summary>
    public string? AppStoreUrl { get; private set; }
    /// <summary>Mobil uygulamanın Google Play sayfası (https://play.google.com/store/apps/details?id=...).</summary>
    public string? PlayStoreUrl { get; private set; }

    /// <summary>App Store adresindeki uygulama numarası (".../id1234567890"); Safari'nin akıllı uygulama bandı için.</summary>
    public static string? AppleAppId(string? appStoreUrl) =>
        appStoreUrl is null ? null : System.Text.RegularExpressions.Regex.Match(appStoreUrl, @"/id(\d{5,})").Groups[1].Value is { Length: > 0 } id ? id : null;

    public void SetAppLinks(string? appStoreUrl, string? playStoreUrl, string updatedBy)
    {
        AppStoreUrl = StoreUrl(appStoreUrl, "App Store", "apps.apple.com");
        PlayStoreUrl = StoreUrl(playStoreUrl, "Google Play", "play.google.com");
        Touch(updatedBy);
    }

    public const int AppVersionMax = 20;
    public const int AppUpdateMessageMax = 300;
    public const string DefaultAppUpdateMessage =
        "BiMektubum'un yeni sürümü yayında. Yeni özellikler ve düzeltmeler için lütfen uygulamayı güncelleyin.";

    /// <summary>
    /// Mağazadaki en güncel Android sürümü (ör. "1.1.1"). Uygulama bundan eskiyse açılışta
    /// "Güncelle / Sonra" uyarısı gösterir. Boşsa uyarı yok.
    /// </summary>
    public string? AndroidLatestVersion { get; private set; }
    /// <summary>Desteklenen en düşük Android sürümü; uygulama bundan eskiyse güncellemeden devam edilemez.</summary>
    public string? AndroidMinVersion { get; private set; }
    public string? IosLatestVersion { get; private set; }
    public string? IosMinVersion { get; private set; }
    /// <summary>Uyarıdaki metin; boşsa <see cref="DefaultAppUpdateMessage"/>.</summary>
    public string? AppUpdateMessage { get; private set; }
    public string AppUpdateMessageText => AppUpdateMessage ?? DefaultAppUpdateMessage;

    public void SetAppUpdate(string? androidLatest, string? androidMin, string? iosLatest, string? iosMin,
        string? message, string updatedBy)
    {
        (AndroidLatestVersion, AndroidMinVersion) = VersionPair(androidLatest, androidMin, "Android");
        (IosLatestVersion, IosMinVersion) = VersionPair(iosLatest, iosMin, "iPhone");
        var text = Guard.Optional(message, "Güncelleme mesajı", AppUpdateMessageMax);
        AppUpdateMessage = text == DefaultAppUpdateMessage ? null : text;
        Touch(updatedBy);
    }

    private static (string? Latest, string? Min) VersionPair(string? latest, string? min, string platform)
    {
        var l = AppVersion.Normalize(latest, $"{platform} güncel sürüm");
        var m = AppVersion.Normalize(min, $"{platform} en düşük sürüm");
        if (l is not null && m is not null && AppVersion.Compare(m, l) > 0)
            throw new DomainException($"{platform}: en düşük sürüm ({m}) güncel sürümden ({l}) büyük olamaz.");
        return (l, m);
    }

    /// <summary>Footer ve ödeme sayfalarında PayTR logosu gösterilsin mi.</summary>
    public bool ShowPayTrLogo { get; private set; } = true;
    /// <summary>Footer ve ödeme sayfalarında "iyzico ile Öde" logosu gösterilsin mi (kart logoları her zaman görünür).</summary>
    public bool ShowIyzicoLogo { get; private set; } = true;

    public void SetPaymentLogos(bool showPayTr, bool showIyzico, string updatedBy)
    {
        ShowPayTrLogo = showPayTr;
        ShowIyzicoLogo = showIyzico;
        Touch(updatedBy);
    }

    public const int SameDayNoteMax = 300;
    /// <summary>Not metninde son ödeme saatinin yerine geçen yer tutucu ("16:00").</summary>
    public const string CutoffPlaceholder = "{saat}";
    public const string DefaultSameDayNote =
        "Saat {saat}'a kadar ödemesi tamamlanan mektuplar aynı gün PTT Kargo/APS Şubesine teslim edilir! 🕊️";

    /// <summary>
    /// Ana sayfada, Mektup Yaz ekranında ve mobil ana sayfada görünen yeşil not (aynı gün postaya teslim).
    /// Boşsa varsayılan metin (<see cref="DefaultSameDayNote"/>) kullanılır. {saat} son ödeme saatine dönüşür.
    /// </summary>
    public string? SameDayNote { get; private set; }
    public bool ShowSameDayNote { get; private set; } = true;

    /// <summary>
    /// Aynı gün postaya verilmek için son ödeme saati (Türkiye saati). Postaya verilme ve tahmini teslim günü
    /// hesabı (<see cref="Letters.PostingSchedule"/>) bunu kullanır. Boşsa 16:00.
    /// </summary>
    public TimeOnly? PostingCutoff { get; private set; }
    public TimeOnly Cutoff => PostingCutoff ?? Letters.PostingSchedule.DefaultCutoff;

    /// <summary>Gösterilecek metin ({saat} son ödeme saatiyle doldurulmuş); not kapalıysa null.</summary>
    public string? SameDayNoteText => ShowSameDayNote
        ? (SameDayNote ?? DefaultSameDayNote).Replace(CutoffPlaceholder, Cutoff.ToString("HH:mm"))
        : null;

    public void SetSameDayNote(bool show, string? text, TimeOnly cutoff, string updatedBy)
    {
        var note = Guard.Optional(text?.ReplaceLineEndings(" "), "Aynı gün teslim notu", SameDayNoteMax);
        if (show && note is null) throw new DomainException("Not gösterilecekse metni boş bırakmayın.");
        if (cutoff.Second != 0 || cutoff.Millisecond != 0) cutoff = new TimeOnly(cutoff.Hour, cutoff.Minute);
        PostingCutoff = cutoff == Letters.PostingSchedule.DefaultCutoff ? null : cutoff;
        ShowSameDayNote = show;
        // Varsayılanla aynıysa saklanmaz (varsayılan değişirse bu kayıt da güncel kalır).
        SameDayNote = note == DefaultSameDayNote ? null : note;
        Touch(updatedBy);
    }

    private static string? StoreUrl(string? value, string name, string host)
    {
        var url = Url(value, name);
        if (url is not null && !string.Equals(new Uri(url).Host, host, StringComparison.OrdinalIgnoreCase))
            throw new DomainException($"{name} adresi {host} ile başlamalıdır (ör. https://{host}/...).");
        return url;
    }
    public IReadOnlyList<SeoPageOverride> PageOverrides => _pages;

    public DateTime UpdatedAt { get; private set; }
    public string? UpdatedBy { get; private set; }

    public static SeoSettings CreateDefault() => new() { Id = SingletonId, UpdatedAt = DateTime.UtcNow, UpdatedBy = "sistem" };

    public void Update(string siteName, string defaultDescription, string? keywords,
        string? googleVerification, string? bingVerification, string? yandexVerification,
        bool allowIndexing, SocialLinks social, string updatedBy)
    {
        SiteName = Guard.Required(siteName, "Site adı", 60);
        DefaultDescription = Guard.Required(defaultDescription, "Varsayılan açıklama", DescriptionMax);
        Keywords = Guard.Optional(keywords, "Anahtar kelimeler", KeywordsMax);
        GoogleVerification = Verification(googleVerification, "Google");
        BingVerification = Verification(bingVerification, "Bing");
        YandexVerification = Verification(yandexVerification, "Yandex");
        AllowIndexing = allowIndexing;
        Social = new SocialLinks
        {
            Instagram = Url(social.Instagram, "Instagram"),
            Facebook = Url(social.Facebook, "Facebook"),
            X = Url(social.X, "X (Twitter)"),
            YouTube = Url(social.YouTube, "YouTube"),
            TikTok = Url(social.TikTok, "TikTok"),
            LinkedIn = Url(social.LinkedIn, "LinkedIn")
        };
        Touch(updatedBy);
    }

    /// <summary>Sayfa başlık / açıklamalarını değiştirir; ikisi de boş olan sayfa varsayılana döner.</summary>
    public void SetPages(IEnumerable<SeoPageOverride> overrides, string updatedBy)
    {
        var list = overrides.Where(o => o.Title is not null || o.Description is not null).ToList();
        var unknown = list.FirstOrDefault(o => Pages.All(p => p.Key != o.Key));
        if (unknown is not null) throw new DomainException($"Bilinmeyen sayfa: {unknown.Key}");
        if (list.GroupBy(o => o.Key).Any(g => g.Count() > 1)) throw new DomainException("Bir sayfa birden fazla kez girilemez.");
        _pages.Clear();
        _pages.AddRange(list);
        Touch(updatedBy);
    }

    public SeoPageOverride? PageFor(string key) => _pages.FirstOrDefault(p => p.Key == key);

    /// <returns>Varsa eski görselin anahtarı (silinmesi için).</returns>
    public string? SetShareImage(string? key, string updatedBy)
    {
        var old = ShareImageKey;
        ShareImageKey = Guard.Optional(key, "Paylaşım görseli", 300);
        Touch(updatedBy);
        return old == ShareImageKey ? null : old;
    }

    private void Touch(string updatedBy)
    {
        UpdatedBy = Guard.Required(updatedBy, "Güncelleyen", 200);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Doğrulama kodu: sadece "content" değeri saklanır. Yönetici tüm meta etiketini yapıştırırsa
    /// (&lt;meta name="google-site-verification" content="..." /&gt;) içinden değer ayıklanır.
    /// </summary>
    private static string? Verification(string? value, string name)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(value, "content\\s*=\\s*[\"']([^\"']*)[\"']",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) value = m.Groups[1].Value.Trim();
        if (value.Length == 0) return null;
        if (value.Length > VerificationMax || value.Any(c => char.IsWhiteSpace(c) || c is '<' or '>' or '"' or '\''))
            throw new DomainException($"{name} doğrulama kodu geçersiz. Sadece content=\"…\" içindeki değeri girin.");
        return value;
    }

    private static string? Url(string? value, string name)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Length > UrlMax || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new DomainException($"{name} adresi https:// ile başlayan geçerli bir bağlantı olmalıdır.");
        return uri.ToString();
    }
}

public interface ISeoSettingsRepository
{
    Task<SeoSettings?> GetAsync(CancellationToken ct = default);
    void Add(SeoSettings settings);
}
