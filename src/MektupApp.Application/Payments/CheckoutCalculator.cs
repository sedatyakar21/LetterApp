using MektupApp.Application.Abstractions;
using MektupApp.Application.Campaigns;
using MektupApp.Application.Letters;
using MektupApp.Application.Loyalty;
using MektupApp.Application.Pricing;
using MektupApp.Domain.Campaigns;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Loyalty;
using MektupApp.Domain.Payments;

namespace MektupApp.Application.Payments;

/// <summary>
/// Ödeme ekranındaki tutarı hesaplar: fiyat listesi → kampanya indirimi → puan kullanımı (1 puan = X ₺) → kazanılacak puan.
/// Hem ödeme sayfası (önizleme) hem ödeme başlatma aynı hesabı kullanır.
/// </summary>
public sealed class CheckoutCalculator(
    LetterPricingPolicy pricing,
    PricingService priceLists,
    LoyaltyService loyalty,
    ILoyaltyAccountRepository loyaltyAccounts,
    ICampaignRepository campaigns,
    MektupApp.Domain.Customers.ICustomerRepository customers,
    IPaymentProvider provider,
    IBankTransferSettingsRepository bankTransfers,
    IPaymentRepository payments,
    ILetterRepository letters)
{
    /// <summary>
    /// Müşterinin başka taslak mektuplarında yarım kalmış, puan ayırmış kart / mobil denemeleri.
    /// Bu mektubun ödemesi o puanı gerektirirse denemeler kapatılır ve puan buraya aktarılır
    /// (kapanan denemeden sonradan para gelirse otomatik iade edilir).
    /// </summary>
    public async Task<IReadOnlyList<(Payment Attempt, Letter Letter)>> OtherPointAttemptsAsync(Letter letter, CancellationToken ct)
    {
        var result = new List<(Payment, Letter)>();
        foreach (var attempt in await payments.ListPendingCardAttemptsForCustomerAsync(letter.CustomerId, ct))
        {
            if (attempt.LetterId == letter.Id || attempt.PointsUsed <= 0) continue;
            // Yalnızca taslak: ödenmiş mektubun puanı serbest bırakılamaz.
            if (await letters.GetAsync(attempt.LetterId, ct) is { Status: LetterStatus.Draft } other)
                result.Add((attempt, other));
        }
        return result;
    }

    public async Task<(QuoteDto Quote, LoyaltyAccount? Account)> CalculateAsync(
        Letter letter, PaymentMethod method, bool usePoints, CancellationToken ct, string? couponCode = null,
        CheckoutChannel channel = CheckoutChannel.Web)
    {
        var prices = await priceLists.GetCurrentAsync(ct);
        var price = pricing.Calculate(letter, method, prices);
        var account = await loyaltyAccounts.GetByCustomerAsync(letter.CustomerId, ct);
        var balance = account?.Balance ?? 0;
        // Taslaktaki mektubun yarım kalmış kart denemesinin (sayfa yenilendi, ödeme yapılmadı) ayırdığı puan
        // yeni ödeme başlarken iade edilir; tutar hesabında da kullanılabilir sayılır.
        if (letter.Status == LetterStatus.Draft && account is not null)
        {
            balance += account.ReservedFor(letter.Id);
            // Başka taslakta yarım kalan denemenin ayırdığı puan da (müşteri ödemeden başka mektuba geçti) kullanılabilir.
            foreach (var id in (await OtherPointAttemptsAsync(letter, ct)).Select(o => o.Letter.Id).Distinct())
                balance += account.ReservedFor(id);
        }
        var settings = await loyalty.GetSettingsAsync(ct);

        // Kampanya: tek kampanya, müşteriye en avantajlı olanı. Mobil ödeme farkı indirim konusu ürüne de eklenir.
        couponCode = string.IsNullOrWhiteSpace(couponCode) ? null : couponCode.Trim().ToUpperInvariant();
        var surcharge = method == PaymentMethod.Mobile ? 1 + prices.MobilePaymentSurchargeRate : 1;
        var cart = new CampaignCart(
            price.Total.Amount,
            letter.Scent is not null ? prices.Scent * surcharge : 0,
            // "Ücretsiz kartpostal" kampanyası bir kartpostalın ücretini düşer (birden fazla seçilse de).
            letter.Postcards.Count > 0 ? prices.Postcard * surcharge : 0,
            // "Fotoğraf: X al, Y öde" kampanyası fotoğraf başı ücretin katları kadar düşer.
            prices.Photo * surcharge,
            letter.Photos.Count);
        var today = TurkeyCalendar.Today;
        var current = await campaigns.ListCurrentAsync(today, ct);
        // Müşteri bilgisi yalnızca hedef kitlesi / kullanım sınırı olan kampanyalar varsa okunur.
        CampaignCustomer? who = null;
        if (current.Any(c => c.HasDiscount && (c.Audience != CampaignAudience.Everyone || c.UsageLimitPerCustomer is not null))
            && await customers.GetAsync(letter.CustomerId, ct) is { } customer)
            who = new CampaignCustomer(customer.Id, customer.CampaignMemberSince, customer.BirthDate, await campaigns.ListUsesAsync(customer.Id, ct));
        var applied = CampaignDiscountPolicy.Best(current, cart, couponCode, today, who, channel);
        var campaignDiscount = applied?.Discount ?? 0;
        var afterCampaign = price.Total.Amount - campaignDiscount;

        // Havale / EFT indirimi kampanyadan sonra, puandan önce uygulanır (yönetim panelindeki oranla).
        var bank = await bankTransfers.GetAsync(ct) ?? BankTransferSettings.CreateDefault();
        var bankDiscount = method == PaymentMethod.BankTransfer && bank.IsAvailable ? bank.DiscountFor(afterCampaign) : 0;
        var afterBankDiscount = afterCampaign - bankDiscount;

        // KDV: fiyatlar KDV hariçtir; indirimlerden sonraki tutara eklenir. MektupPuan KDV dahil tutardan düşer (ödeme aracı).
        var vat = prices.VatFor(afterBankDiscount);
        var withVat = afterBankDiscount + vat;

        // En az bakiyeye ulaşılmadıysa puan kullanılamaz (istek gelse de yok sayılır).
        var redeemable = settings.CanRedeem(balance);
        usePoints &= redeemable;
        var redemption = usePoints ? settings.Redeem(withVat, balance) : default;
        var amountToPay = withVat - redemption.Discount;

        var quote = new QuoteDto(
            letter.Id, method,
            price.Lines.Select(l => (l.Description, l.Amount.Amount)).ToList(),
            price.Total.Amount,
            UsePoints: usePoints,
            PointsBalance: balance,
            PointsUsed: redemption.Points,
            AmountToPay: amountToPay,
            PointsToEarn: settings.CalculateReward(amountToPay),
            LoyaltyEnabled: settings.IsEnabled,
            PointsDiscount: redemption.Discount,
            PointValue: settings.PointValue,
            BalanceValue: settings.ToMoney(balance),
            // Ödeme altyapısı destekliyor ve yönetimde operatör farkı 0'dan büyük girildiyse sunulur.
            MobilePaymentAvailable: provider.SupportsMobilePayment && prices.MobilePaymentOffered,
            ProviderLabel: provider.EnvironmentLabel,
            ProviderIsSimulation: provider.IsSimulation,
            ProviderName: provider.Name)
        {
            Campaign = applied,
            CouponCode = couponCode,
            CouponApplied = applied is not null && current.Any(c => c.Id == applied.CampaignId && c.MatchesCoupon(couponCode)),
            CouponRecognized = current.Any(c => c.HasDiscount && c.PhaseOn(today) == CampaignPhase.Active && c.MatchesCoupon(couponCode)),
            CouponNotEligible = current.Any(c => c.HasDiscount && c.PhaseOn(today) == CampaignPhase.Active && c.MatchesCoupon(couponCode)
                                                 && c.AppliesOn(channel) && !c.IsEligible(who, today)),
            CouponMobileAppOnly = current.Any(c => c.HasDiscount && c.PhaseOn(today) == CampaignPhase.Active && c.MatchesCoupon(couponCode)
                                                   && !c.AppliesOn(channel)),
            // Web'de ödeme yapan müşteriye "uygulamadan öderseniz şu kadar indirim" bilgisi (koşulları tutan en avantajlısı).
            MobileAppOffer = channel == CheckoutChannel.Web
                ? CampaignDiscountPolicy.Best(current.Where(c => c.MobileAppOnly), cart, couponCode, today, who, CheckoutChannel.MobileApp)
                : null,
            CardPaymentAvailable = prices.CardPaymentEnabled,
            BankTransferAvailable = bank.IsAvailable,
            BankTransferRate = bank.DiscountRate,
            BankTransferDiscount = bankDiscount,
            VatRate = prices.VatRate,
            VatAmount = vat,
            GrossTotal = price.Total.Amount + prices.VatFor(price.Total.Amount),
            MinRedeemBalance = settings.MinRedeemBalance,
            PointsRedeemable = redeemable
        };
        return (quote, account);
    }
}
