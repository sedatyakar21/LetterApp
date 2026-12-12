using MektupApp.Application.Abstractions;
using MektupApp.Domain.Seo;

namespace MektupApp.Application.Seo;

/// <summary>Sayfa düzeninin her istekte okuduğu SEO ayarlarının değişmez kopyası.</summary>
public sealed record SeoSnapshot(
    string SiteName,
    string DefaultDescription,
    string? Keywords,
    bool HasShareImage,
    string? GoogleVerification,
    string? BingVerification,
    string? YandexVerification,
    bool AllowIndexing,
    SocialLinks Social,
    IReadOnlyDictionary<string, (string? Title, string? Description)> Pages,
    DateTime UpdatedAt,
    string? UpdatedBy,
    string? AppStoreUrl = null,
    string? PlayStoreUrl = null,
    bool ShowPayTrLogo = true,
    bool ShowIyzicoLogo = true,
    string? SameDayNoteText = null,
    bool ShowSameDayNote = true,
    string? SameDayNote = null,
    TimeOnly? PostingCutoff = null,
    AppUpdateInfo? AppUpdate = null)
{
    /// <summary>Aynı gün postaya verilmek için son ödeme saati (postaya verilme / teslim günü hesabı).</summary>
    public TimeOnly Cutoff => PostingCutoff ?? MektupApp.Domain.Letters.PostingSchedule.DefaultCutoff;

    /// <summary>Bugünden itibaren mektubun postaya verilebileceği en erken gün (son ödeme saatine göre).</summary>
    public DateOnly EarliestPostingDate() => MektupApp.Domain.Letters.PostingSchedule.EarliestPostingDate(Cutoff);

    /// <summary>Panelde düzenlenen metin (özel metin yoksa varsayılan).</summary>
    public string SameDayNoteEdit => SameDayNote ?? SeoSettings.DefaultSameDayNote;

    public (string? Title, string? Description) PageFor(string key) =>
        Pages.TryGetValue(key, out var p) ? p : (null, null);

    /// <summary>En az bir mağaza adresi girilmişse indirme rozetleri gösterilir.</summary>
    public bool HasApps => AppStoreUrl is not null || PlayStoreUrl is not null;

    public string? AppleAppId => SeoSettings.AppleAppId(AppStoreUrl);

    public static SeoSnapshot From(SeoSettings s) => new(
        s.SiteName, s.DefaultDescription, s.Keywords, s.ShareImageKey is not null,
        s.GoogleVerification, s.BingVerification, s.YandexVerification, s.AllowIndexing, s.Social,
        s.PageOverrides.ToDictionary(p => p.Key, p => (p.Title, p.Description)),
        s.UpdatedAt, s.UpdatedBy, s.AppStoreUrl, s.PlayStoreUrl, s.ShowPayTrLogo, s.ShowIyzicoLogo,
        s.SameDayNoteText, s.ShowSameDayNote, s.SameDayNote, s.PostingCutoff,
        new AppUpdateInfo(s.AndroidLatestVersion, s.AndroidMinVersion, s.IosLatestVersion, s.IosMinVersion, s.AppUpdateMessageText));

    /// <summary>Uygulama güncelleme uyarısı ayarları (kayıt yoksa boş: uyarı yok).</summary>
    public AppUpdateInfo AppUpdateOrDefault => AppUpdate ?? new(null, null, null, null, SeoSettings.DefaultAppUpdateMessage);
}

/// <summary>Mobil uygulamanın açılışta gösterdiği güncelleme uyarısı (Yönetim → SEO → Uygulama güncelleme).</summary>
public sealed record AppUpdateInfo(
    string? AndroidLatestVersion, string? AndroidMinVersion,
    string? IosLatestVersion, string? IosMinVersion,
    string Message);

public sealed record UpdateSeoCommand(
    string SiteName,
    string DefaultDescription,
    string? Keywords,
    string? GoogleVerification,
    string? BingVerification,
    string? YandexVerification,
    bool AllowIndexing,
    SocialLinks Social,
    IReadOnlyList<(string Key, string? Title, string? Description)> Pages,
    string? AppStoreUrl = null,
    string? PlayStoreUrl = null);

/// <summary>
/// SEO ayarlarının önbelleği (uygulama ömrü boyunca tek). Ayarlar her sayfada okunduğu için veritabanına
/// kısa aralıklarla gidilir; panelden kaydedilince hemen temizlenir.
/// </summary>
public sealed class SeoCache
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private volatile Entry? _entry;

    private sealed record Entry(SeoSnapshot Value, DateTime ExpiresAt);

    internal SeoSnapshot? Get() => _entry is { } e && e.ExpiresAt > DateTime.UtcNow ? e.Value : null;
    internal void Set(SeoSnapshot value) => _entry = new Entry(value, DateTime.UtcNow + Ttl);
    public void Invalidate() => _entry = null;
}

/// <summary>SEO ayarlarını okur ve yönetim panelinden güncellenmesini sağlar.</summary>
public sealed class SeoService(ISeoSettingsRepository settings, IFileStorage files, IUnitOfWork unitOfWork, SeoCache cache)
{
    private static readonly HashSet<string> AllowedImageExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    public const long MaxImageBytes = 4 * 1024 * 1024;

    public async Task<SeoSnapshot> GetAsync(CancellationToken ct = default)
    {
        if (cache.Get() is { } cached) return cached;
        var snapshot = SeoSnapshot.From(await settings.GetAsync(ct) ?? SeoSettings.CreateDefault());
        cache.Set(snapshot);
        return snapshot;
    }

    public async Task UpdateAsync(UpdateSeoCommand cmd, string updatedBy, CancellationToken ct = default)
    {
        var s = await LoadOrCreateAsync(ct);
        s.Update(cmd.SiteName, cmd.DefaultDescription, cmd.Keywords,
            cmd.GoogleVerification, cmd.BingVerification, cmd.YandexVerification, cmd.AllowIndexing, cmd.Social, updatedBy);
        s.SetPages(cmd.Pages.Select(p => new SeoPageOverride(p.Key, p.Title, p.Description)), updatedBy);
        s.SetAppLinks(cmd.AppStoreUrl, cmd.PlayStoreUrl, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate();
    }

    /// <summary>Footer ve ödeme sayfalarındaki PayTR / iyzico logolarını açar-kapatır.</summary>
    public async Task SetPaymentLogosAsync(bool showPayTr, bool showIyzico, string updatedBy, CancellationToken ct = default)
    {
        var s = await LoadOrCreateAsync(ct);
        s.SetPaymentLogos(showPayTr, showIyzico, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate();
    }

    /// <summary>Aynı gün postaya teslim notu (web ana sayfa, Mektup Yaz ve mobil ana sayfa).</summary>
    public async Task SetSameDayNoteAsync(bool show, string? text, TimeOnly cutoff, string updatedBy, CancellationToken ct = default)
    {
        var s = await LoadOrCreateAsync(ct);
        s.SetSameDayNote(show, text, cutoff, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate();
    }

    /// <summary>Mobil uygulamanın açılışta gösterdiği "yeni sürüm var" / zorunlu güncelleme uyarısı.</summary>
    public async Task SetAppUpdateAsync(string? androidLatest, string? androidMin, string? iosLatest, string? iosMin,
        string? message, string updatedBy, CancellationToken ct = default)
    {
        var s = await LoadOrCreateAsync(ct);
        s.SetAppUpdate(androidLatest, androidMin, iosLatest, iosMin, message, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate();
    }

    public async Task SetShareImageAsync(Stream content, string fileName, long length, string updatedBy, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!AllowedImageExtensions.Contains(ext)) throw new AppException("Paylaşım görseli JPG, PNG veya WEBP olmalıdır.");
        if (length is <= 0 or > MaxImageBytes) throw new AppException("Paylaşım görseli en fazla 4 MB olabilir.");

        var s = await LoadOrCreateAsync(ct);
        var key = await files.SaveAsync(content, ext, ct);
        var old = s.SetShareImage(key, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate();
        if (old is not null) await files.DeleteAsync(old, ct);
    }

    public async Task RemoveShareImageAsync(string updatedBy, CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct);
        if (s is null) return;
        var old = s.SetShareImage(null, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
        cache.Invalidate();
        if (old is not null) await files.DeleteAsync(old, ct);
    }

    public async Task<(Stream Stream, string Key)?> OpenShareImageAsync(CancellationToken ct = default)
    {
        var key = (await settings.GetAsync(ct))?.ShareImageKey;
        if (key is null) return null;
        var stream = await files.OpenAsync(key, ct);
        return stream is null ? null : (stream, key);
    }

    private async Task<SeoSettings> LoadOrCreateAsync(CancellationToken ct)
    {
        var s = await settings.GetAsync(ct);
        if (s is not null) return s;
        s = SeoSettings.CreateDefault();
        settings.Add(s);
        return s;
    }
}
