using MektupApp.Domain.Letters;

namespace MektupApp.Application.Letters;

/// <summary>Cezaevi alıcısının baba adı ve koğuş numarası (adres değişikliğinde birlikte güncellenir).</summary>
public sealed record InmateNoteDto(string? FatherName, string? Ward);

/// <param name="PostalCode">İsteğe bağlı (formlarda şimdilik gizli).</param>
public sealed record AddressDto(string Line, string District, string City, string? PostalCode = null)
{
    public PostalAddress ToDomain() => new(Line, District, City, PostalCode);
    /// <summary>Taslak için: alanlar boş olabilir.</summary>
    public PostalAddress ToDraftDomain() => PostalAddress.Draft(Line, District, City, PostalCode);
    public static AddressDto From(PostalAddress a) => new(a.Line, a.District, a.City, a.PostalCode);
}

public sealed record SaveLetterCommand(
    Guid? LetterId,
    Guid CustomerId,
    string SenderName,
    AddressDto SenderAddress,
    string RecipientName,
    RecipientType RecipientType,
    string? RecipientDetail,
    AddressDto RecipientAddress,
    string? Content,
    /// <summary>Kağıt rengi kodu (Yönetim → Renkler); boşsa beyaz.</summary>
    string? Paper,
    /// <summary>Zarf rengi kodu (Yönetim → Renkler); boşsa beyaz.</summary>
    string? Envelope,
    LetterFont Font,
    InkColor Ink,
    Guid? ScentId,
    IReadOnlyList<Guid>? PostcardIds,
    string? RecipientFatherName = null,
    string? RecipientWard = null,
    TextSize Size = TextSize.Medium,
    string? ContentFormatted = null,
    // Zarfa yazılış tarihi basılsın mı; null: değiştirme (seçeneği göndermeyen istemciler, ör. eski mobil sürüm).
    bool? DateOnEnvelope = null,
    // Takvim eklensin mi; null: değiştirme (seçeneği göndermeyen istemciler, ör. eski mobil sürüm).
    bool? WithCalendar = null,
    // Radyo istek parça; null: değiştirme (seçeneği göndermeyen istemciler, ör. eski mobil sürüm).
    SongRequestInput? SongRequest = null);

/// <summary>
/// Ekstralar adımındaki istek parça seçimi. <see cref="Enabled"/> false: istek parça kaldırılır.
/// <see cref="TermsAccepted"/>: <see cref="TermsText"/> onaylandı mı (null: onay kutusunu göstermeyen istemci, denetlenmez).
/// </summary>
public sealed record SongRequestInput(bool Enabled, Guid? RadioId, DateTime? AirAtUtc, string? Song, string? Artist, string? Message,
    bool? TermsAccepted = null)
{
    public const string TermsText = "Yasalara aykırı, hakaret veya propaganda içeren istekler gönderenin sorumluluğundadır; " +
        "bu tür istekler radyoya iletilmez ve ücret iadesi olmaz. Şarkının çalınması radyonun takdirindedir.";
}

/// <summary>Mektuptaki istek parça ve iletim durumu (müşteri ve yönetim ekranları).</summary>
public sealed record SongRequestDto(Guid RadioId, string RadioName, string Song, string? Artist, string? Message,
    DateTime AirAtUtc, DateTime ForwardAtUtc, SongRequestStatus Status, DateTime? ProcessedAt, string? Note, string? ProgramName = null)
{
    public string SongText => Artist is null ? Song : $"{Song} – {Artist}";
    public string RadioText => ProgramName is null ? RadioName : $"{RadioName} – {ProgramName}";

    public static SongRequestDto? From(Letter l) => l.SongRequest is not { } r ? null
        : new(r.RadioId, r.RadioName, r.Song, r.Artist, r.Message, r.AirAt, r.ForwardAt, l.SongRequestStatus,
            l.SongRequestProcessedAt, l.SongRequestNote, r.ProgramName);
}

/// <summary>
/// Aynı türdeki (cezaevi / asker) son mektubun alıcı ve gönderen bilgileri: yeni mektup formunu doldurmak için.
/// </summary>
public sealed record LetterPrefillDto(
    RecipientType RecipientType,
    string RecipientName,
    string? RecipientDetail,
    string? RecipientFatherName,
    string? RecipientWard,
    AddressDto RecipientAddress,
    string SenderName,
    AddressDto SenderAddress);

public sealed record LetterSummaryDto(
    Guid Id,
    string RecipientName,
    RecipientType RecipientType,
    LetterStatus Status,
    string Preview,
    DateTime UpdatedAt,
    string? TrackingCode,
    bool CanDelete = false);

public sealed record LetterPhotoDto(Guid Id, string OriginalFileName);

/// <param name="Format">PDF, HTML, XML ya da Görsel.</param>
public sealed record LetterInvoiceDto(Guid Id, string FileName, bool IsPdf, DateTime AddedAt, string Format = "PDF")
{
    public string Icon => Format switch { "PDF" => "📄", "Görsel" => "🖼️", _ => "🧾" };
}

public sealed record LetterDocumentDto(Guid Id, string OriginalFileName, bool IsPdf, int PageCount = 1);

public sealed record StatusChangeDto(LetterStatus Status, string Note, DateTime At);

public sealed record LetterDetailsDto(
    Guid Id,
    Guid CustomerId,
    string SenderName,
    AddressDto SenderAddress,
    string RecipientName,
    RecipientType RecipientType,
    string? RecipientDetail,
    AddressDto RecipientAddress,
    string Content,
    LetterStyle Style,
    LetterScent? Scent,
    IReadOnlyList<Postcard> Postcards,
    LetterStatus Status,
    int PageCount,
    decimal? PaidAmount,
    PaymentMethod? PaymentMethod,
    string? TrackingCode,
    IReadOnlyList<LetterPhotoDto> Photos,
    IReadOnlyList<StatusChangeDto> History,
    bool IsEditable,
    bool CanCancel,
    bool CanDelete,
    bool CanChangeAddress,
    DateTime CreatedAt,
    decimal PointsUsed,
    decimal PointsToEarn,
    Guid? ReferrerCustomerId,
    decimal ReferralPointsToEarn,
    decimal PointsDiscount,
    string? Carrier,
    string? CarrierLastMovement,
    DateTime? CarrierLastMovementAt,
    DateTime? CarrierCheckedAt)
{
    public string? CampaignTitle { get; init; }
    public decimal CampaignDiscount { get; init; }
    public string? RecipientFatherName { get; init; }
    public string? RecipientWard { get; init; }
    /// <summary>Zarfta adın altına yazılan ek bilgiler (ör. "Baba adı: Ali · Koğuş: B-12").</summary>
    public string? RecipientNote { get; init; }
    /// <summary>Basılıp zarfa konan belgeler.</summary>
    public IReadOnlyList<LetterDocumentDto> Documents { get; init; } = [];
    /// <summary>Yönetimin eklediği faturalar.</summary>
    public IReadOnlyList<LetterInvoiceDto> Invoices { get; init; } = [];
    public bool CanAttachInvoice { get; init; }
    /// <summary>Müşteriye gösterilen sipariş no (ör. "SY548640"; ekranda "#" ile).</summary>
    public string OrderNo { get; init; } = string.Empty;
    /// <summary>Biçimli metin (kalın / italik / renk); biçim yoksa null.</summary>
    public string? FormattedContent { get; init; }
    /// <summary>Gösterim için güvenli HTML (biçimli metin ya da kodlanmış düz metin).</summary>
    public string ContentHtml => LetterRichText.ToHtml(FormattedContent, Content);
    /// <summary>Zarfta gönderen kutusunun altına yazılış tarihi basılsın mı.</summary>
    public bool DateOnEnvelope { get; init; }
    /// <summary>Mektubun yazılış tarihi (Türkiye saatiyle oluşturulduğu gün).</summary>
    public DateOnly WrittenOn { get; init; }
    /// <summary>Mektupla aynı zarfa takvim konsun mu.</summary>
    public bool WithCalendar { get; init; }
    /// <summary>Müşterinin ödemeye geçerken işaretlediği sipariş onayları (o anki metinleriyle).</summary>
    public IReadOnlyList<string> AcceptedConfirmations { get; init; } = [];
    public DateTime? ConfirmationsAcceptedAt { get; init; }
    /// <summary>Müşteri mektubu kendi listesinden sildi (sipariş kaydı yönetimde kalır).</summary>
    public bool IsDeleted { get; init; }
    /// <summary>Müşteri kendisi iptal edebilir mi (ödemesi alınmış siparişi yalnızca yönetici iptal eder).</summary>
    public bool CanCustomerCancel { get; init; }
    /// <summary>Radyo istek parça (yoksa null).</summary>
    public SongRequestDto? SongRequest { get; init; }

    public static LetterDetailsDto From(Letter l) => new(
        l.Id, l.CustomerId, l.SenderName, AddressDto.From(l.SenderAddress),
        l.Recipient.FullName, l.Recipient.Type, l.Recipient.Detail, AddressDto.From(l.Recipient.Address),
        l.Content, l.Style, l.Scent, l.Postcards.ToList(), l.Status, l.PageCount, l.PaidAmount, l.PaymentMethod, l.TrackingCode,
        l.Photos.Select(p => new LetterPhotoDto(p.Id, p.OriginalFileName)).ToList(),
        l.History.Select(h => new StatusChangeDto(h.Status, h.Note, h.At)).ToList(),
        l.IsEditable, l.CanCancel, l.CanDelete, l.CanChangeAddress, l.CreatedAt,
        l.PointsUsed, l.PointsToEarn, l.ReferrerCustomerId, l.ReferralPointsToEarn, l.PointsDiscount,
        l.Carrier, l.CarrierLastMovement, l.CarrierLastMovementAt, l.CarrierCheckedAt)
    {
        CampaignTitle = l.CampaignTitle,
        CampaignDiscount = l.CampaignDiscount,
        RecipientFatherName = l.Recipient.FatherName,
        RecipientWard = l.Recipient.Ward,
        RecipientNote = l.Recipient.Note,
        FormattedContent = l.FormattedContent,
        DateOnEnvelope = l.DateOnEnvelope,
        WrittenOn = l.WrittenOn,
        WithCalendar = l.WithCalendar,
        Documents = l.Documents.Select(d => new LetterDocumentDto(d.Id, d.OriginalFileName, d.IsPdf, d.PageCount)).ToList(),
        Invoices = l.Invoices.Select(i => new LetterInvoiceDto(i.Id, i.OriginalFileName, i.IsPdf, i.AddedAt, i.Format)).ToList(),
        CanAttachInvoice = l.CanAttachInvoice,
        OrderNo = l.OrderNo,
        AcceptedConfirmations = l.AcceptedConfirmations?.Split('\n', StringSplitOptions.RemoveEmptyEntries) ?? [],
        ConfirmationsAcceptedAt = l.ConfirmationsAcceptedAt,
        IsDeleted = l.IsDeleted,
        CanCustomerCancel = l.CanCustomerCancel,
        SongRequest = SongRequestDto.From(l)
    };
}

/// <param name="Total">Puan indirimi öncesi toplam.</param>
/// <param name="AmountToPay">Kart / mobil ödemeyle tahsil edilecek tutar (Total − PointsDiscount).</param>
/// <param name="PointsDiscount">Kullanılan puanın TL karşılığı.</param>
/// <param name="PointValue">1 puanın TL karşılığı.</param>
/// <param name="BalanceValue">Puan bakiyesinin TL karşılığı.</param>
/// <param name="PointsToEarn">Mektup postaya verildiğinde kazanılacak puan.</param>
public sealed record QuoteDto(
    Guid LetterId,
    PaymentMethod Method,
    IReadOnlyList<(string Description, decimal Amount)> Lines,
    decimal Total,
    bool UsePoints,
    decimal PointsBalance,
    decimal PointsUsed,
    decimal AmountToPay,
    decimal PointsToEarn,
    bool LoyaltyEnabled,
    decimal PointsDiscount,
    decimal PointValue,
    decimal BalanceValue,
    bool MobilePaymentAvailable = true,
    string ProviderLabel = "",
    bool ProviderIsSimulation = false,
    string ProviderName = "")
{
    /// <summary>Uygulanan kampanya (yoksa null). İndirim puan kullanımından önce düşülür.</summary>
    public MektupApp.Domain.Campaigns.AppliedCampaign? Campaign { get; init; }
    /// <summary>Müşterinin girdiği kupon kodu (büyük harfe çevrilmiş).</summary>
    public string? CouponCode { get; init; }
    /// <summary>Girilen kupon, uygulanan kampanyanın kodu mu.</summary>
    public bool CouponApplied { get; init; }
    /// <summary>Girilen kod aktif, indirimli bir kampanyaya ait mi (uygulanmasa bile).</summary>
    public bool CouponRecognized { get; init; }
    /// <summary>Kod geçerli ama müşteri bu kampanyanın hedef kitlesinde değil ya da kullanım hakkı doldu.</summary>
    public bool CouponNotEligible { get; init; }
    /// <summary>Kod geçerli ama yalnızca mobil uygulamadan yapılan ödemelerde kullanılabiliyor.</summary>
    public bool CouponMobileAppOnly { get; init; }
    /// <summary>
    /// Web'deki ödemede: aynı sipariş mobil uygulamadan ödenseydi uygulanacak, uygulamaya özel kampanya (yoksa null).
    /// Yalnızca uygulanan indirimden fazlaysa müşteriye gösterilir (bkz. <see cref="ShowMobileAppOffer"/>).
    /// </summary>
    public MektupApp.Domain.Campaigns.AppliedCampaign? MobileAppOffer { get; init; }
    public bool ShowMobileAppOffer => MobileAppOffer is { } o && o.Discount > CampaignDiscount;
    public decimal CampaignDiscount => Campaign?.Discount ?? 0;
    /// <summary>Kart ile ödeme müşteriye sunuluyor mu (yönetim → Fiyatlar'da açık).</summary>
    public bool CardPaymentAvailable { get; init; } = true;
    /// <summary>Havale / EFT müşteriye sunuluyor mu (yönetim panelinde açık ve hesap bilgileri tam).</summary>
    public bool BankTransferAvailable { get; init; }

    public bool IsAvailable(PaymentMethod method) => method switch
    {
        PaymentMethod.Card => CardPaymentAvailable,
        PaymentMethod.Mobile => MobilePaymentAvailable,
        PaymentMethod.BankTransfer => BankTransferAvailable,
        _ => false
    };

    /// <summary>Ekranda gösterilen sırayla açık ödeme yöntemleri (kart, mobil ödeme, havale / EFT).</summary>
    public IReadOnlyList<PaymentMethod> AvailableMethods =>
        [.. new[] { PaymentMethod.Card, PaymentMethod.Mobile, PaymentMethod.BankTransfer }.Where(IsAvailable)];

    /// <summary>
    /// İstenen yöntem kapalıysa geçilecek yöntem: önce kart, sonra havale / EFT, sonra mobil ödeme (farksız olanlar önce).
    /// Hiçbiri açık değilse null (yalnızca tamamı puan / kampanyayla ödenen sipariş verilebilir).
    /// </summary>
    public PaymentMethod? FallbackMethod =>
        new[] { PaymentMethod.Card, PaymentMethod.BankTransfer, PaymentMethod.Mobile }.Where(IsAvailable).Select(m => (PaymentMethod?)m).FirstOrDefault();

    /// <summary>Ödenecek tutar varken seçili yöntem kapalı: ödeme başlatılamaz (hiçbir yöntem açık değil).</summary>
    public bool PaymentBlocked => AmountToPay > 0 && !IsAvailable(Method);
    /// <summary>Havale / EFT indirim oranı (0,05 = %5).</summary>
    public decimal BankTransferRate { get; init; }
    /// <summary>Seçilen yöntem Havale / EFT ise uygulanan indirim (kampanyadan sonra, puandan önce).</summary>
    public decimal BankTransferDiscount { get; init; }
    /// <summary>KDV oranı (0,20 = %20); 0 ise KDV kalemi gösterilmez.</summary>
    public decimal VatRate { get; init; }
    /// <summary>İndirimler sonrası tutara eklenen KDV (ayrı kalem).</summary>
    public decimal VatAmount { get; init; }
    /// <summary>İndirimsiz, KDV dahil toplam (indirim varsa üstü çizili "ara toplam").</summary>
    public decimal GrossTotal { get; init; }
    /// <summary>Ödemede puan kullanabilmek için gereken en az bakiye (0 = sınır yok).</summary>
    public decimal MinRedeemBalance { get; init; }
    /// <summary>Bakiye en az bakiyeye ulaştı mı (puan bu ödemede kullanılabilir mi).</summary>
    public bool PointsRedeemable { get; init; }
    /// <summary>Puan kullanabilmek için daha kazanılması gereken puan (kullanılabiliyorsa 0).</summary>
    public decimal PointsNeededToRedeem => PointsRedeemable ? 0 : Math.Max(0, MinRedeemBalance - PointsBalance);
}

public sealed record TrackingResultDto(string TrackingCode, string RecipientInitials, string City, LetterStatus Status, IReadOnlyList<StatusChangeDto> History);
