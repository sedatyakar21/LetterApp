using MektupApp.Application.Abstractions;
using MektupApp.Application.Campaigns;
using MektupApp.Application.Customers;
using MektupApp.Application.Letters;
using MektupApp.Application.Loyalty;
using MektupApp.Application.Pricing;
using MektupApp.Application.Reviews;
using MektupApp.Domain.Campaigns;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MektupApp.Web.Api;

/// <param name="Color">Kağıt / zarf renklerinde "#rrggbb" (uygulamadaki renk örneği ve önizleme için); diğerlerinde null.</param>
public sealed record OptionDto(string Value, string Label, string? Color = null);

public sealed record SupportDto(string? WhatsAppNumber, string? WhatsAppDisplay, string? Email, string? Hours);

/// <param name="ReviewReward">Onaylanan yorum başına MektupPuan (Yönetim → MektupPuan); 0: puan verilmez.</param>
public sealed record MobileConfigDto(
    PriceList Prices,
    IReadOnlyList<OptionDto> RecipientTypes,
    IReadOnlyList<OptionDto> PaperColors,
    IReadOnlyList<OptionDto> EnvelopeColors,
    IReadOnlyList<OptionDto> Fonts,
    IReadOnlyList<OptionDto> Inks,
    IReadOnlyList<ScentApiDto> Scents,
    IReadOnlyList<PostcardApiDto> Postcards,
    IReadOnlyList<OptionDto> AcquisitionChannels,
    int MaxPostcards,
    int MaxPhotos,
    long MaxPhotoBytes,
    int MaxDocuments,
    long MaxDocumentBytes,
    int MaxContentLength,
    int CharsPerPage,
    int CharsPerLineBreak,
    int MinPasswordLength,
    bool LoyaltyEnabled,
    bool MobilePaymentAvailable,
    bool PaymentSimulation,
    SupportDto Support,
    PaperWeights? Weights = null,
    IReadOnlyList<OptionDto>? TextSizes = null,
    PageLayoutDto? PageLayout = null,
    IReadOnlyList<OrderConfirmationApiDto>? Confirmations = null,
    string? SameDayNote = null,
    int? PostingCutoffMinutes = null,
    CalendarApiDto? Calendar = null,
    AppUpdateApiDto? AppUpdate = null,
    decimal ReviewReward = 0);

/// <summary>
/// Açılıştaki güncelleme uyarısı (Yönetim → SEO). Uygulama kendi platformunun sürümlerine bakar:
/// LatestVersion'dan eskiyse "Güncelle / Sonra", MinVersion'dan eskiyse zorunlu güncelleme. Null alan: uyarı yok.
/// </summary>
public sealed record AppUpdateApiDto(AppUpdatePlatformDto Android, AppUpdatePlatformDto Ios, string Message);

/// <param name="StoreUrl">Mağaza sayfası (Yönetim → SEO → Mobil uygulama bağlantıları); boşsa null.</param>
public sealed record AppUpdatePlatformDto(string? LatestVersion, string? MinVersion, string? StoreUrl);

/// <summary>Ekstralar adımındaki takvim (Yönetim → Takvim); kapalıysa yapılandırmada null.</summary>
/// <param name="Price">KDV hariç ücret (0: ücretsiz).</param>
/// <param name="FreeMinExtras">En az bu kadar fotoğraf + belge + kartpostal varsa ücretsiz (0: kural yok).</param>
/// <param name="PreviewUrl">Sitenin köküne göre önizleme görseli adresi.</param>
public sealed record CalendarApiDto(string Title, string? Description, string PreviewUrl, decimal Price, int FreeMinExtras);

/// <summary>Sipariş onayı (Kontrol → Ödeme). Audience null: tüm siparişlerde; değilse alıcı türü ("Soldier", "Inmate" ...).</summary>
public sealed record OrderConfirmationApiDto(Guid Id, string Text, string? Audience);

/// <summary>
/// Sayfa sayısı kuralı (sunucudaki LetterPages ile aynı): paragraf başına, seçilen yazı tipi ve boyutunda
/// kaç satır tuttuğu; ilk sayfaya FirstPageLines, sonrakilere OtherPageLines satır sığar.
/// Eski uygulama sürümleri bunun yerine CharsPerPage / CharsPerLineBreak ile kaba tahmin yapar.
/// </summary>
/// <param name="CharsPerLine">Yazı tipi ("Serif") → yazı boyutu ("Medium") → satır başına karakter.</param>
public sealed record PageLayoutDto(int FirstPageLines, int OtherPageLines,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> CharsPerLine);

public sealed record CampaignCardApiDto(
    Guid Id, string Title, string Slug, string Summary, string? BadgeText, string? CouponCode,
    string Phase, string StatusText, string DateRange, string? AudienceText, string? CoverUrl);

public sealed record CampaignDetailApiDto(
    Guid Id, string Title, string Slug, string Summary, string Description, string? BadgeText, string? CouponCode,
    string Phase, string StatusText, string DateRange, string? AudienceText, string? CoverUrl,
    decimal? MinOrderAmount);

public sealed record ReviewApiDto(Guid Id, string AuthorName, string? RecipientCity, int Rating, string Comment, DateTime CreatedAt);

public sealed record ReviewListDto(double Average, int Count, IReadOnlyList<ReviewApiDto> Items, int Page, bool HasNext);

public sealed record StatusChangeApiDto(string Status, string StatusLabel, string Note, DateTime At);

public sealed record TrackingApiDto(string TrackingCode, string RecipientInitials, string City, string Status, string StatusLabel,
    IReadOnlyList<StatusChangeApiDto> History);

/// <summary>Giriş gerektirmeyen içerik: uygulama ayarları, kampanyalar ve yorumlar (gönderi takibi giriş ister: MobileLettersController).</summary>
[Route("api/mobile")]
[AllowAnonymous]
public sealed class MobileContentController(
    PricingService pricing,
    LoyaltyService loyalty,
    CampaignService campaigns,
    ReviewService reviews,
    IPaymentProvider paymentProvider,
    MektupApp.Application.Postcards.PostcardService postcards,
    MektupApp.Application.Scents.ScentService scents,
    WeightService weights,
    LetterColorService colors,
    OrderConfirmationService confirmations,
    MektupApp.Application.Seo.SeoService seo,
    AcquisitionChannelService channels,
    IOptions<SupportOptions> support) : MobileApiController
{
    /// <summary>Formdaki seçenekler, fiyatlar ve sınırlar. Uygulama açılışta bir kez okur.</summary>
    [HttpGet("config")]
    public async Task<MobileConfigDto> Config(CancellationToken ct)
    {
        var s = support.Value;
        var prices = await pricing.GetCurrentAsync(ct);
        var site = await seo.GetAsync(ct);
        var points = await loyalty.GetSettingsAsync(ct);
        // Kağıt / zarf renkleri Yönetim → Renkler'den (silinmemişler, sırasıyla); "Beyaz" standart ve ücretsizdir.
        var palette = await colors.CatalogAsync(ct);
        IReadOnlyList<OptionDto> ColorOptions(LetterColorKind kind) =>
            palette.Choices(kind).Select(c => new OptionDto(c.Code, c.Name, c.Hex)).ToList();
        return new MobileConfigDto(
            prices,
            Options<RecipientType>(), ColorOptions(LetterColorKind.Paper), ColorOptions(LetterColorKind.Envelope),
            Options<LetterFont>(LetterFonts.Selectable),
            Options<InkColor>(),
            // Yönetim → Kokular'daki aktif kokular (sırasıyla); "Kokusuz" uygulamada ilk seçenektir.
            (await scents.ListActiveAsync(ct)).Select(s => new ScentApiDto(s.Id, s.Name)).ToList(),
            // Yönetim panelinden eklenen aktif kartpostallar (sırasıyla); uygulama kategoriye göre gruplar.
            (await postcards.ListActiveAsync(ct)).Select(p => new PostcardApiDto(p.Id, p.Title, p.Category,
                MektupApp.Web.Controllers.PostcardsController.ImageUrl(Url, p.Id, p.UpdatedAt))).ToList(),
            // Yönetim → Bizi Nereden Duydunuz'daki aktif seçenekler (sırasıyla); "Friend" referans no alanını açar.
            (await channels.ListActiveAsync(ct)).Select(c => new OptionDto(c.Key, c.Name)).ToList(),
            Letter.MaxPostcards, Letter.MaxPhotos, LetterService.MaxPhotoBytes,
            Letter.MaxDocuments, LetterService.MaxDocumentBytes, Letter.MaxContentLength,
            LetterPages.CharsPerPage, LetterPages.CharsPerLineBreak, AccountService.MinPasswordLength,
            points.IsEnabled,
            paymentProvider.SupportsMobilePayment && prices.MobilePaymentOffered, paymentProvider.IsSimulation,
            new SupportDto(s.WhatsAppEnabled ? s.Digits : null, s.WhatsAppDisplay, s.Email, s.Hours),
            // Kontrol adımındaki zarfa yazılan tahmini ağırlık için birim ağırlıklar (Yönetim → Ağırlıklar).
            await weights.GetCurrentAsync(ct),
            Options<TextSize>(),
            new PageLayoutDto(LetterPages.FirstPageLines, LetterPages.OtherPageLines, LetterPages.CharsPerLineTable()),
            // Yönetim → Sipariş Onayları (aktif): uygulama alıcı türüne göre süzer, ödemeye geçerken sorar.
            (await confirmations.ListActiveAsync(ct)).Select(c => new OrderConfirmationApiDto(c.Id, c.Text, c.Audience?.ToString())).ToList(),
            // Yönetim → SEO → Aynı gün teslim notu; kapalıysa boş metin (uygulama notu gizler).
            site.SameDayNoteText ?? string.Empty,
            // Aynı gün postaya verilme için son ödeme saati (gece yarısından itibaren dakika; varsayılan 960 = 16:00).
            site.Cutoff.Hour * 60 + site.Cutoff.Minute,
            await pricing.GetCalendarAsync(ct) is { Offered: true } cal
                ? new CalendarApiDto(cal.Title, cal.Description, MektupApp.Web.Controllers.CalendarImageController.PreviewUrl(Url, cal.UpdatedAt),
                    cal.Price, cal.FreeMinExtras)
                : null,
            AppUpdateDto(site),
            points.ReviewReward);
    }

    private static AppUpdateApiDto AppUpdateDto(MektupApp.Application.Seo.SeoSnapshot site)
    {
        var u = site.AppUpdateOrDefault;
        return new AppUpdateApiDto(
            new AppUpdatePlatformDto(u.AndroidLatestVersion, u.AndroidMinVersion, site.PlayStoreUrl),
            new AppUpdatePlatformDto(u.IosLatestVersion, u.IosMinVersion, site.AppStoreUrl),
            u.Message);
    }

    /// <summary>81 il ve ilçeleri (adres formundaki açılır listeler için), Türkçe alfabeye göre sıralı.</summary>
    [HttpGet("locations")]
    [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Any)]
    public IReadOnlyList<Province> Locations([FromServices] TurkeyLocations locations) => locations.Provinces;

    /// <summary>İlin aktif cezaevleri (alıcı türü "Cezaevi" iken adres otomatik doldurmak için). Sitedeki form da kullanır.</summary>
    [HttpGet("prisons")]
    public Task<IReadOnlyList<MektupApp.Application.Prisons.PrisonOptionDto>> Prisons(string? city,
        [FromServices] MektupApp.Application.Prisons.PrisonService prisons, [FromServices] TurkeyLocations locations,
        CancellationToken ct) =>
        // "Istanbul" gibi yazımlar da listedeki il adına çevrilir.
        prisons.ListForCityAsync(locations.Find(city)?.Name ?? city, ct);

    [HttpGet("campaigns")]
    public async Task<IReadOnlyList<CampaignCardApiDto>> Campaigns(CancellationToken ct) =>
        (await campaigns.ListCurrentAsync(ct)).Select(c => new CampaignCardApiDto(
            c.Id, c.Title, c.Slug, c.Summary, c.BadgeText, c.CouponCode, c.Phase.ToString(),
            CampaignText.Status(c.Phase, c.DaysLeft, c.StartDate), CampaignText.DateRange(c.StartDate, c.EndDate),
            AudienceText(c.Audience, c.AudienceDays, c.UsageLimitPerCustomer), CoverUrl(c.Id, c.HasCover))).ToList();

    [HttpGet("campaigns/{slug}")]
    public async Task<ActionResult<CampaignDetailApiDto>> Campaign(string slug, CancellationToken ct)
    {
        var c = await campaigns.GetBySlugAsync(slug, includeDrafts: false, ct);
        if (c is null) return NotFound(new ApiError("Kampanya bulunamadı."));
        return new CampaignDetailApiDto(c.Id, c.Title, c.Slug, c.Summary, c.DescriptionMarkdown, c.BadgeText, c.CouponCode,
            c.Phase.ToString(), CampaignText.Status(c.Phase, c.DaysLeft, c.StartDate), CampaignText.DateRange(c.StartDate, c.EndDate),
            AudienceText(c.Audience, c.AudienceDays, c.UsageLimitPerCustomer), CoverUrl(c.Id, c.HasCover),
            c.DiscountType == CampaignDiscountType.None ? null : c.MinOrderAmount);
    }

    [HttpGet("reviews")]
    public async Task<ReviewListDto> Reviews(int page = 1, CancellationToken ct = default)
    {
        var summary = await reviews.GetSummaryAsync(ct);
        var list = await reviews.ListApprovedAsync(page, 20, ct);
        return new ReviewListDto(summary.Average, summary.Count,
            list.Items.Select(r => new ReviewApiDto(r.Id, r.AuthorName, r.RecipientCity, r.Rating, r.Comment, r.CreatedAt)).ToList(),
            list.Page, list.HasNext);
    }

    private static IReadOnlyList<OptionDto> Options<T>(Func<T, bool>? include = null) where T : struct, Enum =>
        // [Display(Order = n)] varsa ona göre sıralanır (sitedeki açılır listeyle aynı); yoksa tanım sırası.
        Enum.GetValues<T>()
            .Where(v => include?.Invoke(v) ?? true)
            .OrderBy(v => typeof(T).GetField(v.ToString())?.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.DisplayAttribute), false)
                .OfType<System.ComponentModel.DataAnnotations.DisplayAttribute>().FirstOrDefault()?.GetOrder() ?? 10000)
            .Select(v => new OptionDto(v.ToString(), v.DisplayName())).ToList();

    private static string? AudienceText(CampaignAudience audience, int? days, int? limit) =>
        audience == CampaignAudience.Everyone && limit is null ? null : CampaignText.Audience(audience, days, limit);

    private string? CoverUrl(Guid id, bool hasCover) =>
        hasCover ? Url.Action("Cover", "Campaigns", new { id }, Request.Scheme) : null;
}

public static class ApiMapping
{
    public static StatusChangeApiDto ToApi(StatusChangeDto h) => new(h.Status.ToString(), h.Status.DisplayName(), h.Note, h.At);
}
