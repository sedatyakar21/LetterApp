using MektupApp.Application.Abstractions;
using MektupApp.Application.Campaigns;
using MektupApp.Application.Letters;
using MektupApp.Application.Payments;
using MektupApp.Application.Reviews;
using MektupApp.Domain.Campaigns;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Payments;
using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace MektupApp.Web.Api;

// ---------------- İstek / yanıt modelleri ----------------

public sealed record LetterSaveRequest(
    string? SenderName,
    AddressDto? SenderAddress,
    string? RecipientName,
    RecipientType RecipientType,
    string? RecipientDetail,
    AddressDto? RecipientAddress,
    string? Content,
    /// <summary>Kağıt / zarf rengi kodu (yapılandırmadaki paperColors / envelopeColors "value" değeri).</summary>
    string? Paper,
    string? Envelope,
    LetterFont Font,
    InkColor Ink,
    Guid? ScentId,
    IReadOnlyList<Guid>? PostcardIds,
    string? RecipientFatherName = null,
    string? RecipientWard = null,
    TextSize Size = TextSize.Medium,
    /// <summary>
    /// Biçimli metin (kalın / italik / altı çizili / mürekkep; web editörüyle aynı dar HTML). Verilirse metin bundan alınır
    /// ve sunucuda temizlenir; verilmezse (eski uygulama sürümleri) <see cref="Content"/> düz metin olarak yazılır.
    /// </summary>
    string? ContentFormatted = null,
    /// <summary>Zarfa yazılış tarihi basılsın mı; null: değiştirme (seçeneği göndermeyen eski uygulama sürümleri).</summary>
    bool? DateOnEnvelope = null,
    /// <summary>Takvim eklensin mi; null: değiştirme (seçeneği göndermeyen eski uygulama sürümleri).</summary>
    bool? WithCalendar = null);

public sealed record LetterPrefillApiDto(
    string RecipientType, string RecipientName, string? RecipientDetail, string? RecipientFatherName, string? RecipientWard,
    AddressDto RecipientAddress, string SenderName, AddressDto SenderAddress);

/// <param name="CanReview">Teslim edildi ve henüz yorum yazılmadı: listede "Yorum yaz" işareti.</param>
public sealed record LetterSummaryApiDto(Guid Id, string RecipientName, string RecipientType, string Status, string StatusLabel,
    string Preview, DateTime UpdatedAt, string? TrackingCode, bool CanReview = false);

/// <param name="Id">Yönetim panelindeki koku (koku listeden silinmişse boş olabilir).</param>
public sealed record ScentApiDto(Guid? Id, string Name);

/// <param name="Id">Katalogdaki kartpostal; eski (hazır tasarımlı) siparişlerde boş.</param>
/// <param name="ImageUrl">Sitenin köküne göre adres (giriş gerektirmez).</param>
public sealed record PostcardApiDto(Guid? Id, string Title, string Category, string? ImageUrl);

public sealed record PhotoApiDto(Guid Id, string FileName, string Url);

public sealed record ReviewMineDto(int Rating, string Comment, string Status, string StatusLabel, string? RejectionReason);

/// <param name="BankTransfer">Havale / EFT bekleniyorsa gönderilecek hesap, tutar ve açıklama (sipariş no).</param>
public sealed record PendingPaymentApiDto(string MerchantOid, decimal Amount, string? FormUrl, bool Simulation, DateTime CreatedAt,
    BankTransferInstructionsDto? BankTransfer = null);

/// <summary>Havale / EFT hesabı (ödeme sekmesinde, sipariş oluşturulmadan önce gösterilir).</summary>
public sealed record BankAccountApiDto(string BankName, string AccountHolder, string Iban, string? Note, int ValidDays);

public sealed record LetterApiDto(
    Guid Id,
    string SenderName,
    AddressDto SenderAddress,
    string RecipientName,
    string RecipientType,
    string? RecipientDetail,
    AddressDto RecipientAddress,
    string Content,
    string Paper,
    string Envelope,
    string Font,
    string Ink,
    ScentApiDto? Scent,
    IReadOnlyList<PostcardApiDto> Postcards,
    string Status,
    string StatusLabel,
    int PageCount,
    decimal? PaidAmount,
    string? PaymentMethod,
    string? TrackingCode,
    string? Carrier,
    string? CarrierLastMovement,
    DateTime? CarrierLastMovementAt,
    IReadOnlyList<PhotoApiDto> Photos,
    IReadOnlyList<StatusChangeApiDto> History,
    bool IsEditable,
    bool CanCancel,
    bool CanDelete,
    bool CanChangeAddress,
    decimal PointsUsed,
    decimal PointsDiscount,
    decimal PointsToEarn,
    string? CampaignTitle,
    decimal CampaignDiscount,
    DateTime CreatedAt,
    bool CanReview,
    ReviewMineDto? Review,
    PendingPaymentApiDto? PendingPayment,
    string? RecipientFatherName,
    string? RecipientWard,
    string? RecipientNote,
    IReadOnlyList<DocumentApiDto> Documents,
    string TextSize = "Medium",
    string? ContentFormatted = null,
    /// <summary>Zarfta gönderen kutusunun altına yazılış tarihi basılsın mı.</summary>
    bool DateOnEnvelope = false,
    /// <summary>Zarfa basılan yazılış tarihi (yyyy-MM-dd, Türkiye saatiyle oluşturulduğu gün).</summary>
    string? WrittenOn = null,
    /// <summary>Mektupla aynı zarfa takvim konsun mu.</summary>
    bool WithCalendar = false)
{
    /// <summary>Yönetimin siparişe eklediği faturalar (Url: yetkili istekle indirilir).</summary>
    public IReadOnlyList<InvoiceApiDto> Invoices { get; init; } = [];
    /// <summary>Sipariş verildi ama henüz fatura eklenmedi ("hazırlanınca görünecek" bilgisi için).</summary>
    public bool InvoicePending { get; init; }
}

/// <param name="Format">PDF, HTML, XML ya da Görsel.</param>
public sealed record InvoiceApiDto(Guid Id, string FileName, bool IsPdf, string Url, DateTime AddedAt, string Format);

/// <param name="Url">Sitenin köküne göre yol (uygulama tam adrese çevirir).</param>
public sealed record InvoiceLinkDto(string Url);

/// <summary>Fatura indirme bağlantısının imzası (ASP.NET Data Protection, süreli).</summary>
public static class InvoiceLinks
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public static ITimeLimitedDataProtector Protector(IDataProtectionProvider provider) =>
        provider.CreateProtector("MektupApp.InvoiceLink.v1").ToTimeLimitedDataProtector();
}

/// <param name="PageCount">Basılacak yaprak sayısı (PDF sayfa sayısı, görsel 1).</param>
public sealed record DocumentApiDto(Guid Id, string FileName, bool IsPdf, string Url, int PageCount = 1);

public sealed record QuoteLineDto(string Description, decimal Amount);

public sealed record QuoteApiDto(
    string Method,
    IReadOnlyList<QuoteLineDto> Lines,
    decimal Total,
    decimal CampaignDiscount,
    string? CampaignTitle,
    bool UsePoints,
    decimal PointsBalance,
    decimal PointsUsed,
    decimal PointsDiscount,
    decimal BalanceValue,
    decimal AmountToPay,
    decimal PointsToEarn,
    bool LoyaltyEnabled,
    bool MobilePaymentAvailable,
    string ProviderLabel,
    bool ProviderIsSimulation,
    string? CouponCode,
    bool CouponApplied,
    string? CouponMessage,
    bool BankTransferAvailable = false,
    decimal BankTransferPercent = 0,
    decimal BankTransferDiscount = 0,
    BankAccountApiDto? BankAccount = null)
{
    /// <summary>Kart ile ödeme açık mı (yönetim → Fiyatlar).</summary>
    public bool CardPaymentAvailable { get; init; } = true;
    /// <summary>Kart ödemesini alan sağlayıcının adı (PayTR, Garanti BBVA, iyzico ...).</summary>
    public string ProviderName { get; init; } = "";
    /// <summary>Ödenecek tutar var ama açık ödeme yöntemi yok: ödeme başlatılamaz.</summary>
    public bool PaymentBlocked { get; init; }
    /// <summary>KDV oranı (yüzde); 0 ise KDV kalemi yok.</summary>
    public decimal VatPercent { get; init; }
    /// <summary>İndirimler sonrası tutara eklenen KDV (ayrı kalem).</summary>
    public decimal VatAmount { get; init; }
    /// <summary>Puan bu ödemede kullanılabilir mi (bakiye en az bakiyeye ulaştı mı).</summary>
    public bool PointsRedeemable { get; init; }
    /// <summary>Puan kullanımı için gereken en az bakiye (0 = sınır yok).</summary>
    public decimal MinRedeemBalance { get; init; }
    /// <summary>Puan kullanabilmek için daha kazanılması gereken puan.</summary>
    public decimal PointsNeededToRedeem { get; init; }
}

/// <param name="Confirmations">İşaretlenen sipariş onaylarının kimlikleri (eski uygulama sürümlerinde null).</param>
public sealed record PayRequest(PaymentMethod Method, bool UsePoints, string? Coupon, IReadOnlyList<Guid>? Confirmations = null);

/// <param name="FormUrl">Ödeme sağlayıcısının formu (uygulama içi tarayıcıda açılır). Simülasyonda null.</param>
/// <param name="ReturnUrl">Form bitince yönlenilen adres; uygulama bu adrese gelince tarayıcıyı kapatıp sonucu sorgular.</param>
public sealed record PayResponse(bool Completed, string MerchantOid, string? FormUrl, bool Simulation, string ReturnUrl);

public sealed record PaymentStatusApiDto(string MerchantOid, Guid LetterId, string Status, string StatusLabel, decimal Amount, string? FailureReason);

public sealed record SimulateRequest(bool Success);

/// <summary>Alıcı adresi değişikliği; cezaevi alıcısında InmateFields=true ile baba adı ve koğuş da gönderilir (boş değer siler).</summary>
public sealed record ChangeAddressApiRequest(string? Line, string? District, string? City, string? PostalCode,
    bool InmateFields = false, string? FatherName = null, string? Ward = null);

public sealed record ReviewRequest(int Rating, string? Comment);

/// <param name="Slug">Kampanya sayfası (üyeye özelse null).</param>
/// <param name="Headline">"5 fotoğraf al 4 öde"</param>
public sealed record PhotoBundleApiDto(string Title, string? Slug, string Headline, int Buy, int Pay, string? CouponCode,
    bool MobileAppOnly, decimal? MinOrderAmount);

// ---------------- Denetleyici ----------------

/// <summary>Mektuplarım: taslak, fotoğraf, ödeme, iptal, adres değişikliği ve yorum.</summary>
[Route("api/mobile/letters")]
public sealed class MobileLettersController(
    LetterService letters,
    PaymentService payments,
    ReviewService reviews,
    BankTransferService bankTransfers,
    OrderConfirmationService orderConfirmations,
    IPaymentProvider provider) : MobileApiController
{
    /// <summary>Gönderi takibi (giriş gerektirir; yalnızca üyenin kendi mektubu). Adres eski sürümlerle aynı kalır.</summary>
    [HttpGet("~/api/mobile/tracking/{code}")]
    public async Task<ActionResult<TrackingApiDto>> Track(string code, CancellationToken ct)
    {
        var r = await letters.TrackAsync(CustomerId, code, ct);
        if (r is null) return NotFound(new ApiError("Bu takip numarasıyla size ait bir gönderi bulunamadı."));
        return new TrackingApiDto(r.TrackingCode, r.RecipientInitials, r.City, r.Status.ToString(), r.Status.DisplayName(),
            r.History.Select(ApiMapping.ToApi).ToList());
    }

    [HttpGet]
    public async Task<IReadOnlyList<LetterSummaryApiDto>> List(CancellationToken ct)
    {
        var awaiting = (await reviews.ListAwaitingAsync(CustomerId, ct)).Select(a => a.LetterId).ToHashSet();
        return (await letters.ListMineAsync(CustomerId, ct)).Select(l => new LetterSummaryApiDto(
            l.Id, l.RecipientName, l.RecipientType.ToString(), l.Status.ToString(), l.Status.DisplayName(),
            l.Preview, l.UpdatedAt, l.TrackingCode, awaiting.Contains(l.Id))).ToList();
    }

    [HttpGet("{id:guid}")]
    public Task<LetterApiDto> Get(Guid id, CancellationToken ct) => DetailsAsync(id, ct);

    /// <summary>
    /// "Ekstralar" adımında fotoğraf eklerken gösterilecek "X al Y öde" kampanyası (müşterinin yararlanabileceği
    /// en avantajlısı); yoksa 204. Sayaç metnini uygulama fotoğraf sayısına göre kendisi yazar.
    /// </summary>
    [HttpGet("photo-bundle")]
    public async Task<ActionResult<PhotoBundleApiDto>> PhotoBundle([FromServices] CampaignService campaigns, CancellationToken ct) =>
        await campaigns.GetPhotoBundleOfferAsync(CustomerId, ct) is { } b
            ? new PhotoBundleApiDto(b.Title, b.IsPrivate ? null : b.Slug, b.Headline, b.Buy, b.Pay, b.CouponCode, b.MobileAppOnly, b.MinOrderAmount)
            : NoContent();

    /// <summary>Bu türdeki (Inmate / Soldier) son mektubun alıcı ve gönderen bilgileri; yoksa 204.</summary>
    [HttpGet("prefill")]
    public async Task<ActionResult<LetterPrefillApiDto>> Prefill(RecipientType type, CancellationToken ct)
    {
        var p = await letters.GetPrefillAsync(CustomerId, type, ct);
        if (p is null) return NoContent();
        return new LetterPrefillApiDto(p.RecipientType.ToString(), p.RecipientName, p.RecipientDetail, p.RecipientFatherName,
            p.RecipientWard, p.RecipientAddress, p.SenderName, p.SenderAddress);
    }

    [HttpPost]
    public async Task<LetterApiDto> Create(LetterSaveRequest req, CancellationToken ct) =>
        await DetailsAsync(await letters.SaveDraftAsync(ToCommand(null, req), ct), ct);

    [HttpPut("{id:guid}")]
    public async Task<LetterApiDto> Update(Guid id, LetterSaveRequest req, CancellationToken ct) =>
        await DetailsAsync(await letters.SaveDraftAsync(ToCommand(id, req), ct), ct);

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await letters.DeleteAsync(id, CustomerId, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<LetterApiDto> Cancel(Guid id, CancellationToken ct)
    {
        await letters.CancelAsync(id, CustomerId, ct);
        return await DetailsAsync(id, ct);
    }

    /// <summary>
    /// Alıcı adresini değiştirir. Cezaevi alıcısında InmateFields=true ise baba adı ve koğuş da güncellenir
    /// (eski uygulama sürümleri yalnızca adres alanlarını gönderir; o zaman bu bilgiler korunur).
    /// </summary>
    [HttpPut("{id:guid}/address")]
    public async Task<LetterApiDto> ChangeAddress(Guid id, ChangeAddressApiRequest request, CancellationToken ct)
    {
        var address = Clean(new AddressDto(request.Line ?? "", request.District ?? "", request.City ?? "", request.PostalCode), "Alıcı");
        await letters.ChangeRecipientAddressAsync(id, CustomerId, address,
            request.InmateFields ? new InmateNoteDto(request.FatherName, request.Ward) : null, ct);
        return await DetailsAsync(id, ct);
    }

    // ---------------- Fotoğraflar ----------------

    [HttpPost("{id:guid}/photos")]
    [RequestSizeLimit(LetterService.MaxPhotoRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = LetterService.MaxPhotoRequestBytes)]
    public async Task<LetterApiDto> AddPhoto(Guid id, IFormFile? photo, CancellationToken ct)
    {
        if (photo is null) throw new AppException("Lütfen bir fotoğraf seçin.");
        await using (var stream = photo.OpenReadStream())
            await letters.AddPhotoAsync(id, CustomerId, stream, photo.FileName, photo.Length, ct);
        return await DetailsAsync(id, ct);
    }

    [HttpDelete("{id:guid}/photos/{photoId:guid}")]
    public async Task<LetterApiDto> RemovePhoto(Guid id, Guid photoId, CancellationToken ct)
    {
        await letters.RemovePhotoAsync(id, CustomerId, photoId, ct);
        return await DetailsAsync(id, ct);
    }

    [HttpGet("{id:guid}/photos/{photoId:guid}")]
    public async Task<IActionResult> Photo(Guid id, Guid photoId, CancellationToken ct)
    {
        var file = await letters.OpenPhotoAsync(id, photoId, CustomerId, isAdmin: false, ct);
        if (file is null) return NotFound();
        new FileExtensionContentTypeProvider().TryGetContentType(file.Value.FileName, out var contentType);
        return File(file.Value.Stream, contentType ?? "application/octet-stream");
    }

    // ---------------- Belgeler (basılıp zarfa konur) ----------------

    [HttpPost("{id:guid}/documents")]
    [RequestSizeLimit(11 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 11 * 1024 * 1024)]
    public async Task<LetterApiDto> AddDocument(Guid id, IFormFile? document, CancellationToken ct)
    {
        if (document is null) throw new AppException("Lütfen bir belge seçin.");
        await using (var stream = document.OpenReadStream())
            await letters.AddDocumentAsync(id, CustomerId, stream, document.FileName, document.Length, ct);
        return await DetailsAsync(id, ct);
    }

    [HttpDelete("{id:guid}/documents/{documentId:guid}")]
    public async Task<LetterApiDto> RemoveDocument(Guid id, Guid documentId, CancellationToken ct)
    {
        await letters.RemoveDocumentAsync(id, CustomerId, documentId, ct);
        return await DetailsAsync(id, ct);
    }

    [HttpGet("{id:guid}/invoices/{invoiceId:guid}")]
    public async Task<IActionResult> Invoice(Guid id, Guid invoiceId, CancellationToken ct)
    {
        var file = await letters.OpenInvoiceAsync(id, invoiceId, CustomerId, isAdmin: false, ct);
        return file is null ? NotFound() : InvoiceFiles.Serve(this, file.Value.Stream, file.Value.FileName);
    }

    /// <summary>
    /// Faturayı telefonun tarayıcısında / PDF görüntüleyicisinde açmak için 10 dakika geçerli, imzalı bağlantı.
    /// (Dış uygulama Bearer token gönderemez; bağlantı yalnızca bu müşterinin bu faturasını açar.)
    /// </summary>
    [HttpPost("{id:guid}/invoices/{invoiceId:guid}/link")]
    public async Task<InvoiceLinkDto> InvoiceLink(Guid id, Guid invoiceId,
        [FromServices] IDataProtectionProvider dataProtection, CancellationToken ct)
    {
        var letter = await letters.GetAsync(id, CustomerId, ct);
        if (letter.Invoices.All(i => i.Id != invoiceId)) throw new AppException("Fatura bulunamadı.");
        var token = InvoiceLinks.Protector(dataProtection)
            .Protect($"{id:N}.{invoiceId:N}.{CustomerId:N}", InvoiceLinks.Lifetime);
        return new InvoiceLinkDto(Url.Action(nameof(InvoiceByLink), new { t = token })!);
    }

    [AllowAnonymous]
    [HttpGet("invoice-file")]
    public async Task<IActionResult> InvoiceByLink(string? t,
        [FromServices] IDataProtectionProvider dataProtection, CancellationToken ct)
    {
        string payload;
        try { payload = InvoiceLinks.Protector(dataProtection).Unprotect(t ?? ""); }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return Content("Fatura bağlantısının süresi doldu. Lütfen uygulamadan faturaya yeniden dokunun.", "text/plain; charset=utf-8");
        }
        var parts = payload.Split('.');
        if (parts.Length != 3 || !Guid.TryParse(parts[0], out var letterId) || !Guid.TryParse(parts[1], out var invoiceId)
            || !Guid.TryParse(parts[2], out var customerId))
            return NotFound();

        var file = await letters.OpenInvoiceAsync(letterId, invoiceId, customerId, isAdmin: false, ct);
        return file is null ? NotFound() : InvoiceFiles.Serve(this, file.Value.Stream, file.Value.FileName);
    }

    [HttpGet("{id:guid}/documents/{documentId:guid}")]
    public async Task<IActionResult> Document(Guid id, Guid documentId, CancellationToken ct)
    {
        var file = await letters.OpenDocumentAsync(id, documentId, CustomerId, isAdmin: false, ct);
        if (file is null) return NotFound();
        new FileExtensionContentTypeProvider().TryGetContentType(file.Value.FileName, out var contentType);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Value.Stream, contentType ?? "application/octet-stream", file.Value.FileName);
    }

    // ---------------- Ödeme ----------------

    [HttpGet("{id:guid}/quote")]
    public async Task<QuoteApiDto> Quote(Guid id, PaymentMethod method = PaymentMethod.Card, bool usePoints = false,
        string? coupon = null, CancellationToken ct = default)
    {
        // Uygulamadan yapılan ödeme: uygulamaya özel kampanyalar da uygulanır.
        var q = await letters.GetQuoteAsync(id, CustomerId, method, usePoints, ct, coupon, CheckoutChannel.MobileApp);
        // Seçilen yöntem kapalıysa (yönetimde kart / havale kapatıldı, mobil ödeme farkı 0) açık olan ilk yönteme geç.
        if (!q.IsAvailable(q.Method) && q.FallbackMethod is { } fallback)
            q = await letters.GetQuoteAsync(id, CustomerId, fallback, usePoints, ct, coupon, CheckoutChannel.MobileApp);
        var bank = q.BankTransferAvailable ? await bankTransfers.GetAsync(ct) : null;
        string? couponMessage = q.CouponCode switch
        {
            null => null,
            _ when q.CouponApplied => null,
            _ when q.CouponNotEligible => $"\"{q.CouponCode}\" kodu bu hesap için kullanılamıyor (kampanya koşulları veya kullanım sınırı).",
            _ when q.CouponRecognized => $"\"{q.CouponCode}\" kodu geçerli, ancak bu siparişte daha avantajlı bir kampanya uygulandı veya koşullar sağlanmadı.",
            _ => $"\"{q.CouponCode}\" geçerli bir kupon kodu değil."
        };
        return new QuoteApiDto(q.Method.ToString(), q.Lines.Select(l => new QuoteLineDto(l.Description, l.Amount)).ToList(),
            q.Total, q.CampaignDiscount, q.Campaign?.Title, q.UsePoints, q.PointsBalance, q.PointsUsed, q.PointsDiscount,
            q.BalanceValue, q.AmountToPay, q.PointsToEarn, q.LoyaltyEnabled, q.MobilePaymentAvailable, q.ProviderLabel,
            q.ProviderIsSimulation, q.CouponCode, q.CouponApplied, couponMessage,
            q.BankTransferAvailable, decimal.Round(q.BankTransferRate * 100, 2), q.BankTransferDiscount,
            bank is null ? null : new BankAccountApiDto(bank.BankName, bank.AccountHolder, bank.IbanDisplay, bank.Note, bank.ValidDays))
        {
            CardPaymentAvailable = q.CardPaymentAvailable,
            PaymentBlocked = q.PaymentBlocked,
            ProviderName = q.ProviderName,
            VatPercent = decimal.Round(q.VatRate * 100, 2),
            VatAmount = q.VatAmount,
            PointsRedeemable = q.PointsRedeemable,
            MinRedeemBalance = q.MinRedeemBalance,
            PointsNeededToRedeem = q.PointsNeededToRedeem
        };
    }

    /// <summary>
    /// Ödemeyi başlatır. Tutar 0 ise (puan / kampanya) hemen tamamlanır. Değilse uygulama <c>formUrl</c>'i
    /// uygulama içi tarayıcıda açar; kesin sonuç sağlayıcının sunucu bildirimiyle gelir, uygulama durumu sorgular.
    /// </summary>
    [HttpPost("{id:guid}/pay")]
    public async Task<PayResponse> Pay(Guid id, PayRequest req, CancellationToken ct)
    {
        // Sipariş onayları: yeni uygulama sürümleri işaretlenen maddeleri gönderir (eksikse ödeme başlamaz).
        // Eski sürümler alanı göndermez (null); onların ödemesi engellenmez.
        if (req.Confirmations is { } accepted)
            await orderConfirmations.AcceptAsync(id, CustomerId, accepted, ct);
        var returnUrl = $"{Request.Scheme}://{Request.Host}{MobileApi.PaymentReturnPath}";
        var result = await payments.StartAsync(new StartPaymentCommand(
            id, CustomerId, req.Method, req.UsePoints,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1",
            oid => $"{returnUrl}?oid={Uri.EscapeDataString(oid)}",
            string.IsNullOrWhiteSpace(req.Coupon) ? null : req.Coupon, CheckoutChannel.MobileApp), ct);
        return new PayResponse(result.Completed, result.MerchantOid, ExternalFormUrl(result.FormUrl),
            !result.Completed && result.FormUrl is not null && provider.IsSimulation, returnUrl);
    }

    /// <summary>Ödemeden vazgeç: mektup tekrar düzenlenebilir, ayrılan puan iade edilir.</summary>
    [HttpPost("{id:guid}/pay/abandon")]
    public async Task<LetterApiDto> Abandon(Guid id, CancellationToken ct)
    {
        await payments.AbandonAsync(id, CustomerId, ct);
        return await DetailsAsync(id, ct);
    }

    [HttpGet("payments/{oid}")]
    public async Task<ActionResult<PaymentStatusApiDto>> PaymentStatus(string oid, CancellationToken ct)
    {
        var s = await payments.GetStatusAsync(oid, CustomerId, ct);
        if (s is null) return NotFound(new ApiError("Ödeme bulunamadı."));
        // Para çekildi ama mektuba işlenmedi (ödeme sırasında mektup değişti): uygulama başarı göstermesin.
        if (s.Status == Domain.Payments.PaymentStatus.Succeeded && s.FailureReason is not null)
            return new PaymentStatusApiDto(s.MerchantOid, s.LetterId, "Refunded", "İade ediliyor", s.Amount,
                "Ödeme sırasında mektubunuz değiştiği ya da ödeme süresi dolduğu için bu ödeme işlenmedi; tutar kartınıza iade edilir. Güncel tutarla yeniden ödeyebilirsiniz.");
        return new PaymentStatusApiDto(s.MerchantOid, s.LetterId, s.Status.ToString(), s.Status.DisplayName(), s.Amount, s.FailureReason);
    }

    /// <summary>Yalnızca simülasyon sağlayıcısında: bankanın onay / ret bildirimini taklit eder.</summary>
    [HttpPost("payments/{oid}/simulate")]
    public async Task<ActionResult<PaymentStatusApiDto>> Simulate(string oid, SimulateRequest req, CancellationToken ct)
    {
        if (!provider.IsSimulation) return NotFound(new ApiError("Simülasyon kapalı."));
        var s = await payments.GetStatusAsync(oid, CustomerId, ct);
        if (s is null) return NotFound(new ApiError("Ödeme bulunamadı."));
        await payments.CompleteAsync(new PaymentNotification(oid, req.Success, s.Amount,
            req.Success ? null : "Simülasyon: banka işlemi reddetti (kod 0)", IsTest: true), ct);
        return await PaymentStatus(oid, ct);
    }

    // ---------------- Yorum ----------------

    [HttpPost("{id:guid}/review")]
    public async Task<LetterApiDto> Review(Guid id, ReviewRequest req, CancellationToken ct)
    {
        await reviews.SubmitAsync(CustomerId, id, req.Rating, req.Comment ?? string.Empty, ct);
        return await DetailsAsync(id, ct);
    }

    // ---------------- yardımcılar ----------------

    private async Task<LetterApiDto> DetailsAsync(Guid id, CancellationToken ct)
    {
        var l = await letters.GetAsync(id, CustomerId, ct);
        ReviewMineDto? review = null;
        if (l.Status == LetterStatus.Delivered && await reviews.GetForLetterAsync(id, CustomerId, ct) is { } r)
            review = new ReviewMineDto(r.Rating, r.Comment, r.Status.ToString(), r.Status.DisplayName(), r.RejectionReason);

        PendingPaymentApiDto? pending = null;
        if (l.Status == LetterStatus.AwaitingPayment && await payments.GetPendingForLetterAsync(id, CustomerId, ct) is { } p)
        {
            var bank = await payments.GetBankTransferInstructionsAsync(id, CustomerId, ct);
            pending = new PendingPaymentApiDto(p.MerchantOid, p.Amount, ExternalFormUrl(p.FormUrl), bank is null && provider.IsSimulation,
                p.CreatedAt, bank);
        }

        // Müşteri görünümü: torba işlemleri ve tekrarlanan teslim hareketi gizli, teslim alan baş harfleriyle.
        var history = CustomerHistory.ForCustomer(l.History);
        var (lastMovement, lastMovementAt) = CustomerHistory.LastMovementForCustomer(l.CarrierLastMovement, l.CarrierLastMovementAt, l.Carrier, history);

        return new LetterApiDto(
            l.Id, l.SenderName, l.SenderAddress, l.RecipientName, l.RecipientType.ToString(), l.RecipientDetail, l.RecipientAddress,
            l.Content, l.Style.Paper, l.Style.Envelope, l.Style.Font.ToString(), l.Style.Ink.ToString(),
            l.Scent is { } sc ? new ScentApiDto(sc.ScentId, sc.Name) : null,
            l.Postcards.Select(pc => new PostcardApiDto(pc.DesignId, pc.Title, pc.Category,
                pc.DesignId is { } pcId ? MektupApp.Web.Controllers.PostcardsController.ImageUrl(Url, pcId) : null)).ToList(),
            l.Status.ToString(), l.Status.DisplayName(), l.PageCount, l.PaidAmount, l.PaymentMethod?.ToString(), l.TrackingCode,
            l.Carrier, lastMovement, lastMovementAt,
            l.Photos.Select(ph => new PhotoApiDto(ph.Id, ph.OriginalFileName, $"/api/mobile/letters/{l.Id}/photos/{ph.Id}")).ToList(),
            history.Select(ApiMapping.ToApi).ToList(),
            // Ödemesi alınmış siparişi müşteri iptal edemez: uygulamada iptal düğmesi gösterilmez.
            l.IsEditable, l.CanCustomerCancel, l.CanDelete, l.CanChangeAddress,
            l.PointsUsed, l.PointsDiscount, l.PointsToEarn, l.CampaignTitle, l.CampaignDiscount, l.CreatedAt,
            l.Status == LetterStatus.Delivered && review is null, review, pending,
            l.RecipientFatherName, l.RecipientWard, l.RecipientNote,
            l.Documents.Select(d => new DocumentApiDto(d.Id, d.OriginalFileName, d.IsPdf, $"/api/mobile/letters/{l.Id}/documents/{d.Id}", d.PageCount)).ToList(),
            l.Style.Size.ToString(),
            l.FormattedContent is null ? null : l.ContentHtml,
            l.DateOnEnvelope,
            l.WrittenOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            l.WithCalendar)
        {
            Invoices = l.Invoices.Select(i => new InvoiceApiDto(i.Id, i.FileName, i.IsPdf, $"/api/mobile/letters/{l.Id}/invoices/{i.Id}", i.AddedAt, i.Format)).ToList(),
            InvoicePending = l.Invoices.Count == 0 && l.CanAttachInvoice && l.Status != LetterStatus.Cancelled
        };
    }

    /// <summary>Simülasyon formu sitenin kendi sayfasıdır (çerez ister); uygulama onun yerine kendi ekranını gösterir.</summary>
    private static string? ExternalFormUrl(string? formUrl) =>
        formUrl is null || formUrl.StartsWith('/') ? null : formUrl;

    /// <summary>
    /// Taslak, alıcı / gönderen bilgileri eksikken de kaydedilebilir (uygulama mektup adımında taslağı kaydeder);
    /// eksiksiz olmaları ödemeye geçerken sunucuda aranır.
    /// </summary>
    private SaveLetterCommand ToCommand(Guid? id, LetterSaveRequest r) =>
        new(id, CustomerId, r.SenderName?.Trim() ?? "", Clean(r.SenderAddress, "Gönderen"),
            r.RecipientName?.Trim() ?? "", r.RecipientType, string.IsNullOrWhiteSpace(r.RecipientDetail) ? null : r.RecipientDetail.Trim(),
            Clean(r.RecipientAddress, "Alıcı"), r.Content, r.Paper, r.Envelope, r.Font, r.Ink, r.ScentId,
            r.PostcardIds,
            r.RecipientFatherName, r.RecipientWard, r.Size, r.ContentFormatted, r.DateOnEnvelope, r.WithCalendar);

    /// <summary>Boş alanlar kabul edilir (taslak); posta kodu isteğe bağlı, girilirse 5 haneli.</summary>
    private static AddressDto Clean(AddressDto? a, string who)
    {
        var postal = (a?.PostalCode ?? "").Trim();
        if (postal.Length > 0 && (postal.Length != 5 || !postal.All(char.IsAsciiDigit)))
            throw new AppException($"{who} posta kodu 5 haneli olmalıdır.");
        return new AddressDto((a?.Line ?? "").Trim(), (a?.District ?? "").Trim(), (a?.City ?? "").Trim(), postal);
    }
}

/// <summary>Ödeme formundan sonra dönülen sayfa. Uygulama bu adresi yakalayıp kapatır; tarayıcıda açılırsa bilgi verir.</summary>
[AllowAnonymous]
public sealed class MobilePaymentReturnController : Controller
{
    [HttpGet(MobileApi.PaymentReturnPath)]
    public ContentResult Index() => Content(
        "<!doctype html><html lang=\"tr\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
        "<title>BiMektubum</title><body style=\"font-family:system-ui;text-align:center;padding:3rem 1rem;color:#232A3D;background:#F7F6F0\">" +
        "<h1 style=\"font-size:1.3rem\">Ödeme işlemi tamamlandı</h1><p>BiMektubum uygulamasına dönebilirsiniz.</p></body></html>",
        "text/html; charset=utf-8");
}
