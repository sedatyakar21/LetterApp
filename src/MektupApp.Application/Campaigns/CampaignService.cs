using MektupApp.Application.Abstractions;
using MektupApp.Domain.Campaigns;
using MektupApp.Domain.Common;

namespace MektupApp.Application.Campaigns;

public sealed record CampaignCardDto(
    Guid Id,
    string Title,
    string Slug,
    string Summary,
    string? BadgeText,
    string? CouponCode,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool HasCover,
    CampaignPhase Phase,
    int? DaysLeft,
    CampaignDiscountType DiscountType = CampaignDiscountType.None,
    CampaignAudience Audience = CampaignAudience.Everyone,
    int? AudienceDays = null,
    int? UsageLimitPerCustomer = null,
    int SortOrder = 0,
    Guid? TargetCustomerId = null,
    bool MobileAppOnly = false);

public sealed record CampaignDto(
    Guid Id,
    string Title,
    string Slug,
    string Summary,
    string DescriptionMarkdown,
    string? BadgeText,
    string? CouponCode,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool HasCover,
    bool IsPublished,
    CampaignPhase Phase,
    int? DaysLeft,
    DateTime UpdatedAt,
    CampaignDiscountType DiscountType,
    decimal DiscountValue,
    decimal? MinOrderAmount,
    CampaignAudience Audience,
    int? AudienceDays,
    int? UsageLimitPerCustomer,
    int SortOrder = 0,
    Guid? TargetCustomerId = null,
    bool MobileAppOnly = false,
    int? PhotoBuyQuantity = null,
    int? PhotoPayQuantity = null);

public sealed record SaveCampaignCommand(
    string Title,
    string? Slug,
    string Summary,
    string? DescriptionMarkdown,
    string? BadgeText,
    string? CouponCode,
    DateOnly StartDate,
    DateOnly? EndDate,
    CampaignDiscountType DiscountType = CampaignDiscountType.None,
    decimal DiscountValue = 0,
    decimal? MinOrderAmount = null,
    CampaignAudience Audience = CampaignAudience.Everyone,
    int? AudienceDays = null,
    int? UsageLimitPerCustomer = null,
    int SortOrder = 0,
    Guid? TargetCustomerId = null,
    bool MobileAppOnly = false,
    int? PhotoBuyQuantity = null,
    int? PhotoPayQuantity = null);

/// <summary>Uygulamaya özel indirimin sitedeki duyurusu: "Uygulamadan mektup yaz, %20 indirim kazan".</summary>
/// <param name="Headline">İndirim metni (ör. "%20 indirim", "50 ₺ indirim", "ücretsiz koku").</param>
public sealed record MobileAppOfferDto(string Title, string Slug, string Headline, string? CouponCode, CampaignAudience Audience);

/// <summary>Fotoğraf eklerken gösterilen "X al Y öde" kampanyası.</summary>
/// <param name="Buy">X: alınan fotoğraf.</param>
/// <param name="Pay">Y: ücreti ödenen fotoğraf.</param>
/// <param name="IsPrivate">Üyeye özel (kampanya sayfası herkese açık değil, bağlantı verilmez).</param>
public sealed record PhotoBundleOfferDto(string Title, string Slug, int Buy, int Pay, string? CouponCode, bool MobileAppOnly,
    decimal? MinOrderAmount, bool IsPrivate)
{
    /// <summary>"5 fotoğraf al 4 öde"</summary>
    public string Headline => CampaignService.OfferHeadline(CampaignDiscountType.PhotoBundle, 0, Buy, Pay);
}

/// <summary>Üyeye özel indirimin tanımlandığı üye (yönetim formunda gösterilir).</summary>
public sealed record CampaignTargetDto(Guid Id, string FullName, string Email);

/// <summary>"Bugün" Türkiye takvimine göre: kampanya günleri gece yarısı TR saatiyle değişir.</summary>
public static class TurkeyCalendar
{
    public static DateOnly Today => DateOnly.FromDateTime(TurkeyTime.Now);
}

/// <summary>
/// Kampanyalar: ziyaretçi sayfaları ve yönetim. İndirimin ödemede uygulanması: <see cref="Payments.CheckoutCalculator"/>.
/// Üyeye özel kampanyalar (<see cref="Campaign.IsPrivate"/>) ziyaretçi listelerinde ve sayfalarında görünmez.
/// </summary>
public sealed class CampaignService(
    ICampaignRepository campaigns, IFileStorage files, IUnitOfWork unitOfWork,
    MektupApp.Domain.Customers.ICustomerRepository customers)
{
    private static readonly HashSet<string> AllowedImageExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    public const long MaxCoverBytes = 4 * 1024 * 1024;

    // ---------------- Ziyaretçi ----------------

    /// <summary>
    /// Devam eden ve yakında başlayacak kampanyalar: önce yönetimde verilen sıra no (küçük önce);
    /// sıra no eşitse devam edenler (bitişi yakın olan önce), sonra yakında başlayacaklar.
    /// </summary>
    public Task<IReadOnlyList<CampaignCardDto>> ListCurrentAsync(CancellationToken ct = default) => ListCurrentAsync(null, ct);

    /// <param name="viewerId">
    /// Siteye giriş yapmış üye: ona özel tanımlanmış, hâlâ kullanabileceği indirimler listenin en önüne eklenir
    /// (diğer ziyaretçiler bunları görmez).
    /// </param>
    public async Task<IReadOnlyList<CampaignCardDto>> ListCurrentAsync(Guid? viewerId, CancellationToken ct = default)
    {
        var today = TurkeyCalendar.Today;
        var current = await campaigns.ListCurrentAsync(today, ct);
        var personal = viewerId is { } id ? await PersonalCardsAsync(current, id, today, ct) : [];
        var everyone = current
            .Where(c => !c.IsPrivate)
            .Select(c => ToCard(c, today))
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Phase == CampaignPhase.Active ? 0 : 1)
            .ThenBy(c => c.Phase == CampaignPhase.Active ? (c.EndDate ?? DateOnly.MaxValue) : c.StartDate);
        return [.. personal, .. everyone];
    }

    public Task<IReadOnlyList<CampaignCardDto>> ListActiveAsync(CancellationToken ct = default) => ListActiveAsync(null, ct);

    public async Task<IReadOnlyList<CampaignCardDto>> ListActiveAsync(Guid? viewerId, CancellationToken ct = default) =>
        (await ListCurrentAsync(viewerId, ct)).Where(c => c.Phase == CampaignPhase.Active).ToList();

    /// <summary>Üyeye özel, yayında ve kullanım hakkı bitmemiş indirimler: önce devam edenler, bitişi yakın olan önce.</summary>
    private async Task<IReadOnlyList<CampaignCardDto>> PersonalCardsAsync(
        IReadOnlyList<Campaign> current, Guid customerId, DateOnly today, CancellationToken ct)
    {
        var mine = current.Where(c => c.IsPrivate && c.TargetCustomerId == customerId).ToList();
        if (mine.Count == 0) return [];
        var viewer = new CampaignCustomer(customerId, today, null, await campaigns.ListUsesAsync(customerId, ct));
        return mine
            .Where(c => c.IsEligible(viewer, today))
            .Select(c => ToCard(c, today))
            .OrderBy(c => c.Phase == CampaignPhase.Active ? 0 : 1)
            .ThenBy(c => c.Phase == CampaignPhase.Active ? (c.EndDate ?? DateOnly.MaxValue) : c.StartDate)
            .ToList();
    }

    /// <summary>Ziyaretçi bu kampanyayı görebilir mi: yayında ve herkese açık ya da ona özel.</summary>
    private static bool IsVisibleTo(Campaign c, Guid? viewerId) =>
        c.IsPublished && (!c.IsPrivate || (viewerId is { } id && c.TargetCustomerId == id));

    /// <summary>
    /// Sitede (Android "uygulamayı indir" penceresi, ana sayfadaki uygulama bölümü, ödeme ekranı) duyurulacak, devam eden
    /// ve herkese açık uygulamaya özel indirim. Birden fazlaysa sıra no'su küçük olan, eşitse bitişi yakın olan. Yoksa null.
    /// </summary>
    public async Task<MobileAppOfferDto?> GetMobileAppOfferAsync(CancellationToken ct = default)
    {
        var today = TurkeyCalendar.Today;
        var c = (await campaigns.ListCurrentAsync(today, ct))
            .Where(c => c.MobileAppOnly && c.HasDiscount && !c.IsPrivate && c.PhaseOn(today) == CampaignPhase.Active)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.EndDate ?? DateOnly.MaxValue)
            .FirstOrDefault();
        return c is null ? null : new MobileAppOfferDto(c.Title, c.Slug, OfferHeadline(c.DiscountType, c.DiscountValue, c.PhotoBuyQuantity, c.PhotoPayQuantity), c.CouponCode, c.Audience);
    }

    /// <summary>
    /// Mektubun "Ekstralar" adımında fotoğraf eklerken gösterilen "X al Y öde" kampanyası: devam eden, müşterinin
    /// yararlanabileceği (hedef kitle / kullanım sınırı), herkese açık ya da ona özel olanlardan en avantajlısı. Yoksa null.
    /// </summary>
    public async Task<PhotoBundleOfferDto?> GetPhotoBundleOfferAsync(Guid? customerId, CancellationToken ct = default)
    {
        var today = TurkeyCalendar.Today;
        var candidates = (await campaigns.ListCurrentAsync(today, ct))
            .Where(c => c.DiscountType == CampaignDiscountType.PhotoBundle && c.PhaseOn(today) == CampaignPhase.Active
                        && c.PhotoBuyQuantity is not null && c.PhotoPayQuantity is not null
                        && (!c.IsPrivate || c.TargetCustomerId == customerId))
            .ToList();
        if (candidates.Count == 0) return null;

        CampaignCustomer? who = null;
        if (customerId is { } id && await customers.GetAsync(id, ct) is { } customer)
            who = new CampaignCustomer(customer.Id, customer.CampaignMemberSince, customer.BirthDate, await campaigns.ListUsesAsync(customer.Id, ct));
        var c = candidates
            .Where(c => c.IsEligible(who, today))
            // En avantajlısı: fotoğraf başına hediye oranı yüksek olan; eşitse sıra no, sonra bitişi yakın olan.
            .OrderByDescending(c => (decimal)(c.PhotoBuyQuantity!.Value - c.PhotoPayQuantity!.Value) / c.PhotoBuyQuantity.Value)
            .ThenBy(c => c.SortOrder).ThenBy(c => c.EndDate ?? DateOnly.MaxValue)
            .FirstOrDefault();
        return c is null ? null : new PhotoBundleOfferDto(c.Title, c.Slug, c.PhotoBuyQuantity!.Value, c.PhotoPayQuantity!.Value,
            c.CouponCode, c.MobileAppOnly, c.MinOrderAmount, c.IsPrivate);
    }

    /// <summary>"%20 indirim", "50 ₺ indirim", "ücretsiz koku", "ücretsiz kartpostal", "5 fotoğraf al 4 öde".</summary>
    public static string OfferHeadline(CampaignDiscountType type, decimal value, int? photoBuy = null, int? photoPay = null)
    {
        var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
        return type switch
        {
            CampaignDiscountType.Percentage => $"%{value.ToString("0.##", tr)} indirim",
            CampaignDiscountType.FixedAmount => $"{value.ToString("0.##", tr)} ₺ indirim",
            CampaignDiscountType.FreeScent => "ücretsiz koku",
            CampaignDiscountType.FreePostcard => "ücretsiz kartpostal",
            CampaignDiscountType.PhotoBundle => $"{photoBuy} fotoğraf yükle, {photoBuy - photoPay} tanesi hediye",
            _ => "indirim"
        };
    }

    public async Task<IReadOnlyList<CampaignCardDto>> ListEndedAsync(int maxCount, CancellationToken ct = default)
    {
        var today = TurkeyCalendar.Today;
        // Son bitenler alınır, kendi içinde sıra no'ya göre dizilir (eşitse son biten önce).
        return (await campaigns.ListEndedAsync(today, maxCount, ct)).Where(c => !c.IsPrivate).Select(c => ToCard(c, today))
            .OrderBy(c => c.SortOrder).ThenByDescending(c => c.EndDate).ToList();
    }

    /// <param name="includeDrafts">Yönetici önizlemesi için true (taslak ve üyeye özel kampanyalar da açılır).</param>
    public async Task<CampaignDto?> GetBySlugAsync(string slug, bool includeDrafts, CancellationToken ct = default) =>
        await GetBySlugAsync(slug, includeDrafts, null, ct);

    /// <param name="viewerId">Giriş yapmış üye: ona özel kampanyanın sayfası yalnızca kendisine açılır.</param>
    public async Task<CampaignDto?> GetBySlugAsync(string slug, bool includeDrafts, Guid? viewerId, CancellationToken ct = default)
    {
        var c = await campaigns.GetBySlugAsync(Slug.From(slug), ct);
        return c is null || (!includeDrafts && !IsVisibleTo(c, viewerId)) ? null : ToDto(c, TurkeyCalendar.Today);
    }

    public Task<(Stream Stream, string Key)?> OpenCoverAsync(Guid id, bool includeDrafts, CancellationToken ct = default) =>
        OpenCoverAsync(id, includeDrafts, null, ct);

    public async Task<(Stream Stream, string Key)?> OpenCoverAsync(Guid id, bool includeDrafts, Guid? viewerId, CancellationToken ct = default)
    {
        var c = await campaigns.GetAsync(id, ct);
        if (c?.CoverImageKey is null || (!includeDrafts && !IsVisibleTo(c, viewerId))) return null;
        var stream = await files.OpenAsync(c.CoverImageKey, ct);
        return stream is null ? null : (stream, c.CoverImageKey);
    }

    // ---------------- Yönetim ----------------

    public async Task<IReadOnlyList<CampaignCardDto>> ListAllAsync(CancellationToken ct = default)
    {
        var today = TurkeyCalendar.Today;
        return (await campaigns.ListAllAsync(ct)).Select(c => ToCard(c, today)).ToList();
    }

    public async Task<CampaignDto> GetAsync(Guid id, CancellationToken ct = default) =>
        ToDto(await LoadAsync(id, ct), TurkeyCalendar.Today);

    public async Task<Guid> CreateAsync(SaveCampaignCommand cmd, bool publish, CancellationToken ct = default)
    {
        var c = Campaign.Create(cmd.Title, cmd.Summary, cmd.DescriptionMarkdown ?? string.Empty, cmd.StartDate, cmd.EndDate,
            cmd.BadgeText, cmd.CouponCode, cmd.Slug);
        c.SetDiscount(cmd.DiscountType, cmd.DiscountValue, cmd.MinOrderAmount, cmd.PhotoBuyQuantity, cmd.PhotoPayQuantity);
        await SetAudienceAsync(c, cmd, ct);
        c.SetMobileAppOnly(cmd.MobileAppOnly);
        c.SetSortOrder(cmd.SortOrder);
        await EnsureUniqueSlugAsync(c, ct);
        if (publish) c.Publish();
        campaigns.Add(c);
        await unitOfWork.SaveChangesAsync(ct);
        return c.Id;
    }

    public async Task UpdateAsync(Guid id, SaveCampaignCommand cmd, CancellationToken ct = default)
    {
        var c = await LoadAsync(id, ct);
        c.Edit(cmd.Title, cmd.Summary, cmd.DescriptionMarkdown ?? string.Empty, cmd.StartDate, cmd.EndDate, cmd.BadgeText, cmd.CouponCode);
        c.SetDiscount(cmd.DiscountType, cmd.DiscountValue, cmd.MinOrderAmount, cmd.PhotoBuyQuantity, cmd.PhotoPayQuantity);
        await SetAudienceAsync(c, cmd, ct);
        c.SetMobileAppOnly(cmd.MobileAppOnly);
        c.SetSortOrder(cmd.SortOrder);
        if (!string.IsNullOrWhiteSpace(cmd.Slug) && Slug.From(cmd.Slug) != c.Slug)
        {
            c.ChangeSlug(cmd.Slug);
            await EnsureUniqueSlugAsync(c, ct);
        }
        await unitOfWork.SaveChangesAsync(ct);
    }

    public Task PublishAsync(Guid id, CancellationToken ct = default) => ExecuteAsync(id, c => c.Publish(), ct);

    public Task UnpublishAsync(Guid id, CancellationToken ct = default) => ExecuteAsync(id, c => c.Unpublish(), ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var c = await LoadAsync(id, ct);
        var cover = c.CoverImageKey;
        campaigns.Remove(c);
        await unitOfWork.SaveChangesAsync(ct);
        if (cover is not null) await files.DeleteAsync(cover, ct);
    }

    public async Task SetCoverAsync(Guid id, Stream content, string fileName, long length, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!AllowedImageExtensions.Contains(ext))
            throw new AppException("Kapak görseli JPG, PNG veya WEBP olmalıdır.");
        if (length is <= 0 or > MaxCoverBytes)
            throw new AppException("Kapak görseli en fazla 4 MB olabilir.");

        var c = await LoadAsync(id, ct);
        var key = await files.SaveAsync(content, ext, ct);
        var old = c.SetCover(key);
        await unitOfWork.SaveChangesAsync(ct);
        if (old is not null) await files.DeleteAsync(old, ct);
    }

    public async Task RemoveCoverAsync(Guid id, CancellationToken ct = default)
    {
        var c = await LoadAsync(id, ct);
        var old = c.SetCover(null);
        await unitOfWork.SaveChangesAsync(ct);
        if (old is not null) await files.DeleteAsync(old, ct);
    }

    /// <summary>Üye detay sayfasında: bu üyeye özel tanımlanmış indirimler.</summary>
    public async Task<IReadOnlyList<CampaignCardDto>> ListForCustomerAsync(Guid customerId, CancellationToken ct = default)
    {
        var today = TurkeyCalendar.Today;
        return (await campaigns.ListForCustomerAsync(customerId, ct)).Select(c => ToCard(c, today)).ToList();
    }

    /// <summary>Üyeye özel indirim formunda gösterilecek üye; bulunamazsa null.</summary>
    public async Task<CampaignTargetDto?> GetTargetAsync(Guid customerId, CancellationToken ct = default) =>
        await customers.GetAsync(customerId, ct) is { } c ? new CampaignTargetDto(c.Id, c.FullName, c.Email.Value) : null;

    // ---------------- yardımcılar ----------------

    private async Task SetAudienceAsync(Campaign c, SaveCampaignCommand cmd, CancellationToken ct)
    {
        if (cmd.Audience == CampaignAudience.SpecificCustomer && cmd.TargetCustomerId is { } target
            && await customers.GetAsync(target, ct) is null or { IsDeleted: true })
            throw new AppException("İndirimin tanımlanacağı üye bulunamadı.");
        c.SetAudience(cmd.Audience, cmd.AudienceDays, cmd.UsageLimitPerCustomer, cmd.TargetCustomerId);
    }

    private async Task EnsureUniqueSlugAsync(Campaign c, CancellationToken ct)
    {
        var baseSlug = c.Slug;
        for (var n = 2; await campaigns.SlugExistsAsync(c.Slug, c.Id, ct); n++)
            c.ChangeSlug(Slug.WithSuffix(baseSlug, n));
    }

    private async Task ExecuteAsync(Guid id, Action<Campaign> action, CancellationToken ct)
    {
        action(await LoadAsync(id, ct));
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<Campaign> LoadAsync(Guid id, CancellationToken ct) =>
        await campaigns.GetAsync(id, ct) ?? throw new AppException("Kampanya bulunamadı.");

    private static CampaignCardDto ToCard(Campaign c, DateOnly today) =>
        new(c.Id, c.Title, c.Slug, c.Summary, c.BadgeText, c.CouponCode, c.StartDate, c.EndDate,
            c.CoverImageKey is not null, c.PhaseOn(today), c.DaysLeftOn(today), c.DiscountType,
            c.Audience, c.AudienceDays, c.UsageLimitPerCustomer, c.SortOrder, c.TargetCustomerId, c.MobileAppOnly);

    private static CampaignDto ToDto(Campaign c, DateOnly today) =>
        new(c.Id, c.Title, c.Slug, c.Summary, c.DescriptionMarkdown, c.BadgeText, c.CouponCode, c.StartDate, c.EndDate,
            c.CoverImageKey is not null, c.IsPublished, c.PhaseOn(today), c.DaysLeftOn(today), c.UpdatedAt,
            c.DiscountType, c.DiscountValue, c.MinOrderAmount, c.Audience, c.AudienceDays, c.UsageLimitPerCustomer,
            c.SortOrder, c.TargetCustomerId, c.MobileAppOnly, c.PhotoBuyQuantity, c.PhotoPayQuantity);
}
