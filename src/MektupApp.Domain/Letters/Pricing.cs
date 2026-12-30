using MektupApp.Domain.Common;

namespace MektupApp.Domain.Letters;

/// <summary>Fiyat listesi (value object). Varsayılan değerler yapılandırmadan okunabilir.</summary>
public sealed record PriceList
{
    public decimal BasePrice { get; init; } = 290m;     // 1 sayfa + zarf + posta
    public decimal ExtraPage { get; init; } = 30m;
    public decimal Photo { get; init; } = 20m;
    /// <summary>Basılıp zarfa konan belgenin sayfa başı ücreti (PDF'in her sayfası; görsel 1 sayfa).</summary>
    public decimal Document { get; init; } = 25m;
    public decimal Postcard { get; init; } = 35m;
    public decimal ColoredPaper { get; init; } = 15m;
    public decimal ColoredEnvelope { get; init; } = 15m;
    public decimal Scent { get; init; } = 40m;
    /// <summary>Mektuba eklenen takvim seçeneği müşterilere sunuluyor mu (yönetim → Takvim).</summary>
    public bool CalendarEnabled { get; init; }
    /// <summary>Takvim ücreti (KDV hariç; 0: her zaman ücretsiz).</summary>
    public decimal Calendar { get; init; }
    /// <summary>
    /// Mektupta en az bu kadar ek (fotoğraf + belge + kartpostal) varsa takvim ücretsizdir. 0: kural kapalı.
    /// </summary>
    public int CalendarFreeMinExtras { get; init; }
    /// <summary>Radyo istek parça Ekstralar adımında sunuluyor mu (yönetim → Radyolar).</summary>
    public bool SongRequestEnabled { get; init; }
    /// <summary>İstek parça ücreti (KDV hariç; yönetim → Fiyatlar).</summary>
    public decimal SongRequest { get; init; }

    /// <summary>Verilen sayıda ekle takvim ücretsiz mi (ücret 0 ya da "en az N ek" kuralı sağlanıyor).</summary>
    public bool CalendarIsFree(int extras) => Calendar <= 0 || (CalendarFreeMinExtras > 0 && extras >= CalendarFreeMinExtras);

    /// <summary>Kredi / banka kartıyla ödeme müşteriye sunulsun mu (yönetim → Fiyatlar). Kapalıysa kart ödemesi başlatılamaz.</summary>
    public bool CardPaymentEnabled { get; init; } = true;
    public decimal MobilePaymentSurchargeRate { get; init; } = 0.30m;
    /// <summary>Operatör farkı 0 girildiyse mobil ödeme müşteriye sunulmaz.</summary>
    public bool MobilePaymentOffered => MobilePaymentSurchargeRate > 0;
    /// <summary>KDV oranı (0,20 = %20). Fiyatlar KDV hariç girilir; KDV ödeme özetinde ayrı kalem olarak eklenir. 0: KDV eklenmez.</summary>
    public decimal VatRate { get; init; }

    /// <summary>Verilen (indirimler sonrası) tutarın KDV'si, kuruşa yuvarlanmış.</summary>
    public decimal VatFor(decimal amount) => amount <= 0 ? 0 : decimal.Round(amount * VatRate, 2, MidpointRounding.AwayFromZero);

    public void Validate()
    {
        if (BasePrice <= 0) throw new DomainException("Temel fiyat sıfırdan büyük olmalıdır.");
        if (new[] { ExtraPage, Photo, Document, Postcard, ColoredPaper, ColoredEnvelope, Scent, Calendar, SongRequest }.Any(p => p < 0))
            throw new DomainException("Ek ücretler negatif olamaz.");
        if (CalendarFreeMinExtras is < 0 or > 100)
            throw new DomainException("Takvim için ücretsiz ek sayısı 0 ile 100 arasında olmalıdır.");
        if (MobilePaymentSurchargeRate is < 0 or > 1)
            throw new DomainException("Mobil ödeme farkı %0 ile %100 arasında olmalıdır.");
        if (VatRate is < 0 or > 1)
            throw new DomainException("KDV oranı %0 ile %100 arasında olmalıdır.");
    }
}

/// <summary>
/// Geçerli fiyat listesini tutan aggregate (sistemde tek kayıt).
/// Fiyatlar yönetim panelinden değiştirilir; değişiklik yalnızca yeni ödemeleri etkiler.
/// </summary>
public sealed class PricingSettings : AggregateRoot
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    private PricingSettings() { } // EF Core

    public PriceList Prices { get; private set; } = new();
    public DateTime UpdatedAt { get; private set; }
    public string? UpdatedBy { get; private set; }

    public static PricingSettings Create(PriceList prices)
    {
        prices.Validate();
        return new PricingSettings { Id = SingletonId, Prices = prices, UpdatedAt = DateTime.UtcNow, UpdatedBy = "sistem" };
    }

    public void Update(PriceList prices, string updatedBy)
    {
        prices.Validate();
        Prices = prices;
        UpdatedBy = Guard.Required(updatedBy, "Güncelleyen", 200);
        UpdatedAt = DateTime.UtcNow;
    }

    // ---------------- Takvim (Ekstralar adımında sunulan, mektupla aynı zarfa konan takvim) ----------------

    public const int CalendarTitleMax = 100;
    public const int CalendarDescriptionMax = 500;
    public const int CalendarFileNameMax = 260;
    public const string DefaultCalendarTitle = "Takvim Ekle";

    /// <summary>Müşteriye gösterilen başlık (boşsa <see cref="DefaultCalendarTitle"/>).</summary>
    public string? CalendarTitle { get; private set; }
    /// <summary>Müşteriye gösterilen kısa açıklama (isteğe bağlı).</summary>
    public string? CalendarDescription { get; private set; }
    /// <summary>Müşteriye gösterilen önizleme görselinin dosya anahtarı.</summary>
    public string? CalendarPreviewKey { get; private set; }
    /// <summary>Basılacak takvim dosyasının (PDF / görsel) anahtarı ve özgün adı.</summary>
    public string? CalendarPrintKey { get; private set; }
    public string? CalendarPrintFileName { get; private set; }
    /// <summary>Takvim görselleri son değiştiğinde (önbellek tazelemek için adrese eklenir).</summary>
    public DateTime? CalendarUpdatedAt { get; private set; }

    public string CalendarTitleText => string.IsNullOrWhiteSpace(CalendarTitle) ? DefaultCalendarTitle : CalendarTitle;

    /// <summary>Takvim seçeneğini, fiyatını ve metinlerini günceller. Açmak için önizleme görseli yüklenmiş olmalıdır.</summary>
    public void SetCalendar(bool enabled, decimal price, int freeMinExtras, string? title, string? description, string updatedBy)
    {
        if (enabled && CalendarPreviewKey is null)
            throw new DomainException("Takvimi müşterilere açmadan önce önizleme görselini yükleyin.");
        var prices = Prices with { CalendarEnabled = enabled, Calendar = price, CalendarFreeMinExtras = freeMinExtras };
        prices.Validate();
        title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (title?.Length > CalendarTitleMax) throw new DomainException($"Takvim başlığı en fazla {CalendarTitleMax} karakter olabilir.");
        if (description?.Length > CalendarDescriptionMax) throw new DomainException($"Takvim açıklaması en fazla {CalendarDescriptionMax} karakter olabilir.");
        Prices = prices;
        CalendarTitle = title;
        CalendarDescription = description;
        UpdatedBy = Guard.Required(updatedBy, "Güncelleyen", 200);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Radyo istek parça özelliğini açar / kapatır (yönetim → Radyolar).</summary>
    public void SetSongRequestEnabled(bool enabled, string updatedBy)
    {
        Prices = Prices with { SongRequestEnabled = enabled };
        UpdatedBy = Guard.Required(updatedBy, "Güncelleyen", 200);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <returns>Eski görselin anahtarı (silinmesi için; yoksa null).</returns>
    public string? ReplaceCalendarPreview(string key)
    {
        var old = CalendarPreviewKey;
        CalendarPreviewKey = Guard.Required(key, "Önizleme görseli", 500);
        CalendarUpdatedAt = DateTime.UtcNow;
        return old;
    }

    /// <returns>Eski baskı dosyasının anahtarı (silinmesi için; yoksa null).</returns>
    public string? ReplaceCalendarPrint(string key, string fileName)
    {
        var old = CalendarPrintKey;
        CalendarPrintKey = Guard.Required(key, "Baskı dosyası", 500);
        var name = Path.GetFileName(fileName ?? "").Trim();
        CalendarPrintFileName = name.Length == 0 ? "takvim" : name.Length > CalendarFileNameMax ? name[^CalendarFileNameMax..] : name;
        CalendarUpdatedAt = DateTime.UtcNow;
        return old;
    }
}

public interface IPricingSettingsRepository
{
    Task<PricingSettings?> GetAsync(CancellationToken ct = default);
    void Add(PricingSettings settings);
}

public sealed record PriceLine(string Description, Money Amount);

public sealed record PriceBreakdown(IReadOnlyList<PriceLine> Lines, Money Total);

/// <summary>
/// Domain servisi: mektubun fiyatını seçilen özelliklere, ödeme yöntemine ve geçerli
/// fiyat listesine göre hesaplar. Durumsuzdur; tek bir entity'ye ait olmayan saf bir iş kuralıdır.
/// </summary>
public sealed class LetterPricingPolicy
{
    public PriceBreakdown Calculate(Letter letter, PaymentMethod method, PriceList prices)
    {
        var lines = new List<PriceLine> { new("Mektup (1 sayfa, zarf ve kayıtlı posta)", new Money(prices.BasePrice)) };

        var extraPages = letter.PageCount - 1;
        if (extraPages > 0)
            lines.Add(new($"Ek sayfa × {extraPages}", new Money(prices.ExtraPage) * extraPages));

        if (letter.Photos.Count > 0)
            lines.Add(new($"Fotoğraf × {letter.Photos.Count}", new Money(prices.Photo) * letter.Photos.Count));

        // Belgeler basılan sayfa başına ücretlenir (PDF'in sayfa sayısı; görsel 1 sayfa).
        if (letter.Documents.Count > 0)
        {
            var documentPages = letter.Documents.Sum(d => Math.Max(1, d.PageCount));
            lines.Add(new(letter.Documents.Count == 1
                    ? $"Belge ({documentPages} sayfa)"
                    : $"Belge × {letter.Documents.Count} ({documentPages} sayfa)",
                new Money(prices.Document) * documentPages));
        }

        if (letter.Postcards.Count > 0)
            lines.Add(new(letter.Postcards.Count == 1 ? "Kartpostal" : $"Kartpostal × {letter.Postcards.Count}",
                new Money(prices.Postcard) * letter.Postcards.Count));

        if (letter.Style.HasColoredPaper)
            lines.Add(new("Renkli kağıt", new Money(prices.ColoredPaper)));

        if (letter.Style.HasColoredEnvelope)
            lines.Add(new("Renkli zarf", new Money(prices.ColoredEnvelope)));

        if (letter.Scent is not null)
            lines.Add(new("Koku", new Money(prices.Scent)));

        if (letter.WithCalendar && prices.CalendarEnabled)
            lines.Add(prices.CalendarIsFree(letter.ExtraItemCount)
                ? new("Takvim (hediye)", Money.Zero)
                : new("Takvim", new Money(prices.Calendar)));

        if (letter.SongRequest is not null)
            lines.Add(new("Radyo istek parça", new Money(prices.SongRequest)));

        var subtotal = lines.Aggregate(Money.Zero, (sum, l) => sum + l.Amount);

        if (method == PaymentMethod.Mobile)
            lines.Add(new($"Mobil ödeme operatör farkı (%{prices.MobilePaymentSurchargeRate * 100:0})",
                subtotal * prices.MobilePaymentSurchargeRate));

        var total = lines.Aggregate(Money.Zero, (sum, l) => sum + l.Amount);
        return new PriceBreakdown(lines, total);
    }
}
