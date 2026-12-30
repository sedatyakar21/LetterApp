using MektupApp.Application.Abstractions;
using MektupApp.Application.Loyalty;
using MektupApp.Domain.Campaigns;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Loyalty;
using MektupApp.Domain.Payments;

namespace MektupApp.Application.Payments;

/// <param name="ResultUrlFor">Ödeme sonrası müşterinin döneceği sayfanın adresi (sipariş no'ya göre).</param>
public sealed record StartPaymentCommand(
    Guid LetterId,
    Guid CustomerId,
    PaymentMethod Method,
    bool UsePoints,
    string CustomerIp,
    Func<string, string> ResultUrlFor,
    string? CouponCode = null,
    CheckoutChannel Channel = CheckoutChannel.Web);

/// <param name="Completed">true: ödeme tamamlandı (tamamı puanla ödendi), forma yönlendirme yok.</param>
public sealed record StartPaymentResult(bool Completed, string MerchantOid, string? FormUrl);

public sealed record PaymentStatusDto(
    string MerchantOid,
    Guid LetterId,
    PaymentStatus Status,
    decimal Amount,
    string? FormUrl,
    string? FailureReason,
    DateTime CreatedAt);

public sealed record PaymentRowDto(
    string MerchantOid,
    string Provider,
    PaymentMethod Method,
    PaymentStatus Status,
    decimal Amount,
    decimal? PaidTotal,
    decimal PointsUsed,
    string? FailureReason,
    bool IsTest,
    RefundStatus RefundStatus,
    decimal? RefundedAmount,
    string? RefundError,
    DateTime CreatedAt,
    DateTime? CompletedAt)
{
    /// <summary>Tutara dahil KDV ve oranı.</summary>
    public decimal VatAmount { get; init; }
    public decimal VatRate { get; init; }
    /// <summary>Ödeme anında sabitlenen indirimler (fiyat dökümü için).</summary>
    public string? CampaignTitle { get; init; }
    public decimal CampaignDiscount { get; init; }
    public decimal BankTransferDiscount { get; init; }
    public decimal PointsDiscount { get; init; }

    /// <summary>KDV dahil sipariş tutarı (puan düşülmeden önce).</summary>
    public decimal TotalWithVat => Amount + PointsDiscount;
    /// <summary>İndirimler sonrası KDV matrahı.</summary>
    public decimal NetBeforeVat => TotalWithVat - VatAmount;
    /// <summary>İndirimsiz, KDV hariç ara toplam (ürün kalemlerinin toplamı).</summary>
    public decimal Subtotal => NetBeforeVat + CampaignDiscount + BankTransferDiscount;
    /// <summary>Kampanya + havale indirimi.</summary>
    public decimal TotalDiscount => CampaignDiscount + BankTransferDiscount;
}

/// <summary>Havale / EFT talimatı: hesap bilgileri, gönderilecek tutar, açıklamaya yazılacak sipariş no ve son gün.</summary>
public sealed record BankTransferInstructionsDto(string BankName, string AccountHolder, string Iban, decimal Amount,
    string Reference, string? Note, DateTime DueAt, decimal Discount);

/// <summary>Sağlayıcının ödeme sayfasına gönderilecek açık deneme (tutar sunucudaki kayıttan gelir).</summary>
public sealed record ProviderCheckoutDto(string MerchantOid, decimal Amount, string Email);

public enum PaymentCompletion { Paid, Failed, AlreadyProcessed, LateSuccessRefunded, LateSuccessRefundFailed, Unknown }

/// <summary>
/// Ödeme use case'leri. Akış:
///  1) StartAsync: tutar sabitlenir, puan ayrılır, sağlayıcı formu hazırlanır. Kart / mobil ödemede mektup
///     taslak kalır; yalnızca havale siparişi "Ödeme Bekleniyor" olup kilitlenir.
///  2) CompleteAsync: sağlayıcının imzalı bildirimi gelir → mektup ödenir; başarısızsa taslak kalır + puan iade.
///  3) AbandonAsync / ExpireStaleAsync: müşteri vazgeçti veya süre doldu → deneme kapanır, mektup taslak + puan iade.
/// </summary>
public sealed class PaymentService(
    ILetterRepository letters,
    ICustomerRepository customers,
    IPaymentRepository payments,
    ILoyaltyAccountRepository loyaltyAccounts,
    LoyaltyService loyalty,
    CheckoutCalculator checkout,
    IPaymentProviders providers,
    IBankTransferSettingsRepository bankTransfers,
    IUnitOfWork unitOfWork)
{
    public const string PointsOnlyProvider = "MektupPuan";

    /// <summary>Yeni ödemelerde kullanılan (yönetimden seçilen) sağlayıcı.</summary>
    private IPaymentProvider provider => providers.Active;

    public string ProviderName => provider.Name;
    public bool ProviderIsSimulation => provider.IsSimulation;
    /// <summary>false: ödeme formu çerçevede değil, tam sayfa açılır (iyzico).</summary>
    public bool ProviderOpensInFrame => provider.OpensInFrame;

    public async Task<StartPaymentResult> StartAsync(StartPaymentCommand cmd, CancellationToken ct = default)
    {
        var letter = await LoadOwnedLetterAsync(cmd.LetterId, cmd.CustomerId, ct);
        letter.EnsureReadyForCheckout();
        Letters.LetterService.EnsureSongRequestStillValid(letter, DateTime.UtcNow);
        // Taslakta açık kalmış önceki kart denemesi (ödeme sekmesi yeniden açıldı, yöntem / kupon değişti) kapatılır;
        // ayırdığı puan iade edilir ki yeni tutar hesabında kullanılabilsin.
        await CloseOpenCardAttemptsAsync(letter, "Yeni ödeme denemesi başlatıldı.", ct);
        if (cmd.Method == PaymentMethod.Mobile && !provider.SupportsMobilePayment)
            throw new AppException("Mobil ödeme şu an kullanılamıyor. Lütfen başka bir ödeme yöntemi seçin.");
        var bank = await bankTransfers.GetAsync(ct) ?? BankTransferSettings.CreateDefault();
        if (cmd.Method == PaymentMethod.BankTransfer && !bank.IsAvailable)
            throw new AppException("Havale / EFT ile ödeme şu an kullanılamıyor. Lütfen başka bir ödeme yöntemi seçin.");

        var customer = await customers.GetAsync(cmd.CustomerId, ct) ?? throw new AppException("Müşteri bulunamadı.");
        var (quote, account) = await checkout.CalculateAsync(letter, cmd.Method, cmd.UsePoints, ct, cmd.CouponCode, cmd.Channel);
        // Operatör farkı yönetimde 0 yapıldıysa mobil ödeme, Fiyatlar'da kapatıldıysa kart ödemesi kapalıdır.
        // Tutarın tamamı puan / kampanyayla karşılanıyorsa yöntem önemli değildir (tahsilat yapılmaz).
        if (cmd.Method == PaymentMethod.Mobile && !quote.MobilePaymentAvailable)
            throw new AppException("Mobil ödeme şu an kullanılamıyor. Lütfen başka bir ödeme yöntemi seçin.");
        if (cmd.Method == PaymentMethod.Card && quote.AmountToPay > 0 && !quote.CardPaymentAvailable)
            throw new AppException(quote.FallbackMethod is null
                ? "Şu an çevrimiçi ödeme alınamıyor. Lütfen daha sonra tekrar deneyin."
                : "Kart ile ödeme şu an kullanılamıyor. Lütfen başka bir ödeme yöntemi seçin.");
        // Kupon girilmiş ama artık geçerli değilse (süresi doldu vb.) müşteri farklı tutarla karşılaşmasın.
        if (quote.CouponCode is not null && !quote.CouponApplied)
            throw new AppException($"\"{quote.CouponCode}\" kupon kodu geçerli değil veya bu sipariş için kullanılamıyor.");
        var (referrerId, referralPoints) = await ReferralRewardAsync(customer, quote.AmountToPay, ct);

        // Boştaki bakiye yetmiyorsa puan, başka taslakta yarım kalmış denemeden alınır (müşteri ödemeden başka
        // mektuba geçti): o deneme kapanır, puanı iade edilir. Kapanan denemeden sonradan para gelirse otomatik iade edilir.
        if (quote.PointsUsed > 0 && account is not null && quote.PointsUsed > account.Balance)
            foreach (var (attempt, other) in await checkout.OtherPointAttemptsAsync(letter, ct))
                await CloseUnpaidAsync(attempt, other, p => p.Expire("Başka bir mektubun ödemesine geçildi."),
                    "Başka bir mektubun ödemesine geçildi; ayrılan puan serbest bırakıldı.", ct);

        // Kampanya indirimiyle tutar 0'a inerse de ödeme formu açılmaz.
        var pointsOnly = quote.AmountToPay == 0;
        var bankTransfer = !pointsOnly && cmd.Method == PaymentMethod.BankTransfer;
        var payment = Payment.Start(letter.Id, customer.Id,
            pointsOnly ? PointsOnlyProvider : bankTransfer ? BankTransferSettings.ProviderName : provider.Name, cmd.Method,
            quote.AmountToPay, quote.PointsUsed, quote.PointsDiscount, quote.PointsToEarn, referrerId, referralPoints,
            quote.Campaign);
        payment.SetBankTransferDiscount(quote.BankTransferDiscount);
        payment.SetVat(quote.VatRate, quote.VatAmount);
        payments.Add(payment);

        // Puan, ödeme başlarken ayrılır: aynı puan iki ayrı ödemede kullanılamaz.
        // Ödeme başarısız olur veya süresi dolarsa iade edilir.
        if (quote.PointsUsed > 0)
            (account ?? throw new AppException("Puan hesabı bulunamadı.")).Spend(letter.Id, quote.PointsUsed);

        if (pointsOnly)
        {
            payment.Succeed(0, isTest: false);
            ApplyToLetter(letter, payment);
            await unitOfWork.SaveChangesAsync(ct);
            return new StartPaymentResult(true, payment.MerchantOid, null);
        }

        // Sağlayıcıya gitmeden önce kaydet: bildirim çok hızlı gelse bile kaydı bulabilsin.
        // Kart / mobil ödemede mektup taslak kalır (ödeme alınmazsa "Ödeme Bekleniyor"a düşmez);
        // havale siparişi ise para gelene kadar kilitlenir.
        if (bankTransfer)
        {
            letter.BeginPayment(payment.MerchantOid);
            letter.PlaceBankTransferOrder(payment.Amount);
        }
        else
        {
            letter.AttachCardPayment(payment.MerchantOid);
        }
        await unitOfWork.SaveChangesAsync(ct);

        // Havale / EFT: ödeme formu yok; müşteri banka hesabına gönderir, yönetici gelen parayı onaylar.
        if (bankTransfer) return new StartPaymentResult(false, payment.MerchantOid, null);

        var start = await provider.StartAsync(new PaymentStartRequest(
            payment.MerchantOid,
            payment.Amount,
            new PaymentBuyer(customer.FullName, customer.Email.Value, "0" + customer.Phone.Value,
                letter.SenderAddress.ToString(), cmd.CustomerIp, letter.SenderAddress.City, customer.Id.ToString("N")),
            [new PaymentBasketItem($"Mektup gönderimi - {letter.Recipient.FullName}", payment.Amount, 1)],
            cmd.ResultUrlFor(payment.MerchantOid),
            cmd.ResultUrlFor(payment.MerchantOid)), ct);

        if (!start.Succeeded || start.FormUrl is null)
        {
            await CloseUnpaidAsync(payment, letter, p => p.Fail(start.Error ?? "Ödeme formu açılamadı."),
                "Ödeme başlatılamadı.", ct);
            throw new AppException($"Ödeme başlatılamadı: {start.Error ?? "bilinmeyen hata"}. Lütfen tekrar deneyin.");
        }

        payment.AttachForm(start.FormUrl);
        await unitOfWork.SaveChangesAsync(ct);
        return new StartPaymentResult(false, payment.MerchantOid, start.FormUrl);
    }

    /// <summary>
    /// Sağlayıcının (imzası doğrulanmış) bildirimini işler. Aynı bildirim birden fazla gelebilir;
    /// ilki işlenir, sonrakiler "zaten işlendi" döner.
    /// </summary>
    public async Task<PaymentCompletion> CompleteAsync(PaymentNotification n, CancellationToken ct = default)
    {
        var payment = await payments.GetByMerchantOidAsync(n.MerchantOid, ct);
        if (payment is null) return PaymentCompletion.Unknown;

        var letter = await letters.GetAsync(payment.LetterId, ct);

        if (!payment.IsPending)
        {
            // Deneme kapandıktan sonra (vazgeçildi / süre doldu) para çekildiyse otomatik iade edilir.
            if (n.Success && payment.Status != PaymentStatus.Succeeded)
                return await RefundLateSuccessAsync(payment, n, ct);
            return PaymentCompletion.AlreadyProcessed;
        }

        if (!n.Success)
        {
            await CloseUnpaidAsync(payment, letter, p => p.Fail(n.FailureReason ?? "Ödeme onaylanmadı."),
                $"Ödeme başarısız: {n.FailureReason ?? "banka onay vermedi"}", ct);
            return PaymentCompletion.Failed;
        }

        // Deneme hâlâ açık ama mektup artık onu beklemiyor (ödeme sırasında mektup değişti / silindi):
        // para mektuba işlenmez, iade edilir; ayrılan puan da geri verilir.
        if (letter is null || !letter.HasOpenPayment(payment.MerchantOid))
        {
            await RefundSpentPointsAsync(payment, ct);
            return await RefundLateSuccessAsync(payment, n, ct);
        }

        try
        {
            // Mektup taslak kaldığından ödeme sürerken bilgileri eksiltilmiş olabilir: o durumda işlenmez, iade edilir.
            ApplyToLetter(letter, payment);
        }
        catch (DomainException)
        {
            letter.AbandonPayment("Ödeme mektuba işlenemedi, iade edildi.");
            await RefundSpentPointsAsync(payment, ct);
            return await RefundLateSuccessAsync(payment, n, ct);
        }
        payment.Succeed(n.TotalAmount, n.IsTest);
        await unitOfWork.SaveChangesAsync(ct);
        return PaymentCompletion.Paid;
    }

    /// <summary>Müşteri ödeme sayfasından vazgeçti: mektup tekrar düzenlenebilir, ayrılan puan iade edilir.</summary>
    public async Task AbandonAsync(Guid letterId, Guid customerId, CancellationToken ct = default)
    {
        var letter = await LoadOwnedLetterAsync(letterId, customerId, ct);
        // Taslak: bağı kopmuş olanlar dahil açık kart denemelerinin hepsi kapanır, ayrılan puan iade edilir.
        if (letter.Status == LetterStatus.Draft)
        {
            await CloseOpenCardAttemptsAsync(letter, "Müşteri ödemeden vazgeçti.", ct);
            if (letter.PaymentReference is not null)
            {
                letter.AbandonPayment("Ödemeden vazgeçildi.");
                await unitOfWork.SaveChangesAsync(ct);
            }
            return;
        }
        if (letter.PaymentReference is null || letter.Status != LetterStatus.AwaitingPayment) return;

        var payment = await payments.GetByMerchantOidAsync(letter.PaymentReference, ct);
        if (payment is { IsPending: true })
            await CloseUnpaidAsync(payment, letter, p => p.Expire("Müşteri ödemeden vazgeçti."), "Ödemeden vazgeçildi.", ct);
        else
        {
            letter.AbandonPayment("Ödemeden vazgeçildi.");
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    /// <summary>Arka plan görevi: sonucu gelmeyen eski ödeme denemelerini kapatır.</summary>
    public async Task<int> ExpireStaleAsync(TimeSpan maxAge, int maxCount, CancellationToken ct = default)
    {
        // Kart / mobil ödemeler dakikalarla, havale / EFT siparişleri ayarlardaki gün sayısıyla beklenir.
        var bank = await bankTransfers.GetAsync(ct) ?? BankTransferSettings.CreateDefault();
        var stale = (await payments.ListPendingOlderThanAsync(DateTime.UtcNow - maxAge, maxCount, ct))
            .Concat(await payments.ListPendingBankTransfersOlderThanAsync(DateTime.UtcNow - TimeSpan.FromDays(bank.ValidDays), maxCount, ct))
            .ToList();
        var closed = 0;
        foreach (var payment in stale)
        {
            // Sonucu tarayıcıyla dönen sağlayıcıda (PTT) müşteri dönüş sayfasına gelmeden çıkmış olabilir:
            // kapatmadan önce sağlayıcıya sorulur; para çekildiyse ödeme tamamlanır.
            // Sorgu, ödemeyi alan sağlayıcıya yapılır (yönetimden sağlayıcı değiştirilmiş olabilir).
            if (!payment.IsBankTransfer && providers.ForPayment(payment.Provider) is { } owner
                && await owner.QueryAsync(payment.MerchantOid, ct) is { Success: true } paid)
            {
                await CompleteAsync(paid, ct);
                continue;
            }

            var letter = await letters.GetAsync(payment.LetterId, ct);
            await CloseUnpaidAsync(payment, letter, p => p.Expire(payment.IsBankTransfer
                    ? $"Havale / EFT {bank.ValidDays} gün içinde gelmedi." : "Ödeme süresi doldu."),
                payment.IsBankTransfer ? "Havale / EFT süresinde gelmedi; sipariş taslağa döndü." : "Ödeme süresi doldu.", ct);
            closed++;
        }
        return closed;
    }

    // ---------------- Havale / EFT (yönetici onayı) ----------------

    /// <summary>Yönetici, bankaya gelen havaleyi onaylar: mektup ödenir (müşteriye "sipariş alındı" bildirimi gider).</summary>
    public async Task ConfirmBankTransferAsync(Guid letterId, CancellationToken ct = default)
    {
        var (payment, letter) = await LoadPendingBankTransferAsync(letterId, ct);
        payment.Succeed(payment.Amount, isTest: false);
        ApplyToLetter(letter, payment);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Yönetici, havalenin gelmediğini işaretler: sipariş taslağa döner, ayrılan puan iade edilir.</summary>
    public async Task RejectBankTransferAsync(Guid letterId, string? reason, CancellationToken ct = default)
    {
        var (payment, letter) = await LoadPendingBankTransferAsync(letterId, ct);
        var why = string.IsNullOrWhiteSpace(reason) ? "Havale / EFT ulaşmadı." : reason.Trim();
        await CloseUnpaidAsync(payment, letter, p => p.Fail(why), $"Havale / EFT onaylanmadı: {why}", ct);
    }

    /// <summary>Müşteriye gösterilecek havale bilgileri (banka hesabı, tutar, açıklama, son gün).</summary>
    public async Task<BankTransferInstructionsDto?> GetBankTransferInstructionsAsync(Guid letterId, Guid? customerId, CancellationToken ct = default)
    {
        var letter = await letters.GetAsync(letterId, ct);
        if (letter is null || (customerId is { } c && letter.CustomerId != c)) return null;
        if (letter.Status != LetterStatus.AwaitingPayment || letter.PaymentReference is null) return null;
        var payment = await payments.GetByMerchantOidAsync(letter.PaymentReference, ct);
        if (payment is not { IsPending: true, IsBankTransfer: true }) return null;
        var bank = await bankTransfers.GetAsync(ct) ?? BankTransferSettings.CreateDefault();
        return new BankTransferInstructionsDto(bank.BankName, bank.AccountHolder, bank.IbanDisplay, payment.Amount,
            letter.OrderNo, bank.Note, payment.CreatedAt.AddDays(bank.ValidDays), payment.BankTransferDiscount);
    }

    private async Task<(Payment Payment, Letter Letter)> LoadPendingBankTransferAsync(Guid letterId, CancellationToken ct)
    {
        var letter = await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.");
        if (letter.Status != LetterStatus.AwaitingPayment || letter.PaymentReference is null)
            throw new AppException("Bu sipariş havale / EFT beklemiyor.");
        var payment = await payments.GetByMerchantOidAsync(letter.PaymentReference, ct);
        if (payment is not { IsPending: true, IsBankTransfer: true })
            throw new AppException("Bu sipariş havale / EFT beklemiyor.");
        return (payment, letter);
    }

    /// <summary>
    /// Sağlayıcının ödeme sayfasına yönlendirmek için açık ödeme denemesi (giriş gerektirmez: mobil uygulama içi
    /// tarayıcıda oturum çerezi yoktur). Yalnızca bekleyen ve verilen sağlayıcıya ait deneme döner.
    /// </summary>
    public async Task<ProviderCheckoutDto?> GetOpenCheckoutAsync(string merchantOid, string providerName, CancellationToken ct = default)
    {
        var p = await payments.GetByMerchantOidAsync(merchantOid, ct);
        if (p is not { IsPending: true } || p.Provider != providerName) return null;
        var customer = await customers.GetAsync(p.CustomerId, ct);
        return new ProviderCheckoutDto(p.MerchantOid, p.Amount, customer?.Email.Value ?? string.Empty);
    }

    public async Task<PaymentStatusDto?> GetStatusAsync(string merchantOid, Guid customerId, CancellationToken ct = default)
    {
        var p = await payments.GetByMerchantOidAsync(merchantOid, ct);
        return p is null || p.CustomerId != customerId ? null : ToStatus(p);
    }

    /// <summary>Mektubun bekleyen ödemesi (müşteri ödeme sayfasını kapattıysa geri dönebilsin).</summary>
    public async Task<PaymentStatusDto?> GetPendingForLetterAsync(Guid letterId, Guid customerId, CancellationToken ct = default)
    {
        var letter = await LoadOwnedLetterAsync(letterId, customerId, ct);
        if (letter.Status != LetterStatus.AwaitingPayment || letter.PaymentReference is null) return null;
        var p = await payments.GetByMerchantOidAsync(letter.PaymentReference, ct);
        return p is { IsPending: true } ? ToStatus(p) : null;
    }

    public async Task<IReadOnlyList<PaymentRowDto>> ListForLetterAsync(Guid letterId, CancellationToken ct = default) =>
        (await payments.ListForLetterAsync(letterId, ct))
            .Select(p => new PaymentRowDto(p.MerchantOid, p.Provider, p.Method, p.Status, p.Amount, p.PaidTotal, p.PointsUsed,
                p.FailureReason, p.IsTest, p.RefundStatus, p.RefundedAmount, p.RefundError, p.CreatedAt, p.CompletedAt)
            {
                VatAmount = p.VatAmount, VatRate = p.VatRate, CampaignTitle = p.CampaignTitle,
                CampaignDiscount = p.CampaignDiscount, BankTransferDiscount = p.BankTransferDiscount, PointsDiscount = p.PointsDiscount
            })
            .ToList();

    // ---------------- yardımcılar ----------------

    private static void ApplyToLetter(Letter letter, Payment p) =>
        letter.MarkPaid(new Money(p.Amount), p.Method, p.MerchantOid, p.PointsUsed, p.PointsToEarn,
            p.ReferrerCustomerId, p.ReferralPointsToEarn, pointsDiscount: p.PointsDiscount,
            campaign: p.CampaignId is { } id ? new AppliedCampaign(id, p.CampaignTitle!, p.CampaignDiscount) : null);

    /// <summary>
    /// Taslaktaki mektubun açık kalmış kart / mobil denemelerini kapatır ve ayırdıkları puanı iade eder.
    /// Mektup düzenlenince (ör. Mektuplarım'dan dönüp kaydedince) denemeyle bağı kopar ama deneme ve ayrılan puan
    /// açık kalır; bu yüzden yalnızca mektubun referansına değil, mektuba ait tüm bekleyen denemelere bakılır.
    /// </summary>
    private async Task CloseOpenCardAttemptsAsync(Letter letter, string note, CancellationToken ct)
    {
        if (letter.Status != LetterStatus.Draft) return;
        foreach (var open in await payments.ListPendingCardAttemptsForLetterAsync(letter.Id, ct))
            await CloseUnpaidAsync(open, letter, p => p.Expire(note), note, ct);
        // Denemesi kapanmış ama iadesi yapılmamış eski bir puan ayırması kaldıysa o da iade edilir
        // (taslaktaki mektubun ödenmiş bir denemesi olamaz).
        if (await loyaltyAccounts.GetByCustomerAsync(letter.CustomerId, ct) is { } account && account.ReservedFor(letter.Id) > 0)
        {
            account.RefundSpent(letter.Id, "Ödeme tamamlanmadı, ayrılan puan iade edildi.");
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    /// <summary>Ödenmeden kapanan deneme: durumu işaretle, mektubu taslağa döndür, ayrılan puanı iade et.</summary>
    private async Task CloseUnpaidAsync(Payment payment, Letter? letter, Action<Payment> close, string letterNote, CancellationToken ct)
    {
        close(payment);
        if (letter is not null && letter.HasOpenPayment(payment.MerchantOid))
            letter.AbandonPayment(letterNote);

        await RefundSpentPointsAsync(payment, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task RefundSpentPointsAsync(Payment payment, CancellationToken ct)
    {
        if (payment.PointsUsed > 0 && await loyaltyAccounts.GetByCustomerAsync(payment.CustomerId, ct) is { } account)
            account.RefundSpent(payment.LetterId, "Ödeme tamamlanmadı, ayrılan puan iade edildi.");
    }

    private async Task<PaymentCompletion> RefundLateSuccessAsync(Payment payment, PaymentNotification n, CancellationToken ct)
    {
        payment.RecordLateSuccess(n.TotalAmount, n.IsTest);
        await unitOfWork.SaveChangesAsync(ct);

        var owner = providers.ForPayment(payment.Provider);
        var refund = owner is null
            ? new PaymentRefundResult(false, $"{payment.Provider} sağlayıcısının bilgileri sunucuda tanımlı değil; iade elle yapılmalı.")
            : await owner.RefundAsync(payment.MerchantOid, payment.RefundableAmount, ct);
        if (refund.Succeeded) payment.MarkRefunded(payment.RefundableAmount);
        else payment.MarkRefundFailed(refund.Error ?? "İade yapılamadı.");
        await unitOfWork.SaveChangesAsync(ct);

        return refund.Succeeded ? PaymentCompletion.LateSuccessRefunded : PaymentCompletion.LateSuccessRefundFailed;
    }

    private async Task<(Guid? ReferrerId, decimal Points)> ReferralRewardAsync(Customer customer, decimal amountCharged, CancellationToken ct)
    {
        if (customer.ReferredByCustomerId is not { } refId || await customers.GetAsync(refId, ct) is not { IsActive: true })
            return (null, 0);
        return (refId, (await loyalty.GetSettingsAsync(ct)).CalculateReferralReward(amountCharged));
    }

    private async Task<Letter> LoadOwnedLetterAsync(Guid letterId, Guid customerId, CancellationToken ct)
    {
        var letter = await letters.GetAsync(letterId, ct);
        if (letter is null || letter.IsDeleted || letter.CustomerId != customerId)
            throw new AppException("Mektup bulunamadı.");
        return letter;
    }

    private static PaymentStatusDto ToStatus(Payment p) =>
        new(p.MerchantOid, p.LetterId, p.Status, p.Amount, p.FormUrl, p.FailureReason, p.CreatedAt);
}

/// <summary>Ödemesi alınmış mektup iptal edilince, ödeme sağlayıcısında iade başlatır.</summary>
public sealed class PaymentRefundHandler(IPaymentRepository payments, IPaymentProviders providers, IUnitOfWork unitOfWork)
    : IDomainEventHandler<LetterCancelledAfterPayment>
{
    public async Task HandleAsync(LetterCancelledAfterPayment e, CancellationToken ct)
    {
        var payment = await payments.GetSucceededForLetterAsync(e.LetterId, ct);
        if (payment is null || payment.RefundableAmount <= 0) return;
        // İade, ödemeyi alan sağlayıcıdan yapılır (o sırada aktif olan başka olabilir). Puan / havale ödemelerinin sağlayıcısı yoktur.
        if (providers.ForPayment(payment.Provider) is not { } provider) return;

        var refund = await provider.RefundAsync(payment.MerchantOid, payment.RefundableAmount, ct);
        if (refund.Succeeded) payment.MarkRefunded(payment.RefundableAmount);
        else payment.MarkRefundFailed(refund.Error ?? "İade yapılamadı.");
        await unitOfWork.SaveChangesAsync(ct);
    }
}
