using MektupApp.Application.Letters;
using MektupApp.Domain.Letters;

namespace MektupApp.Web.Tests;

/// <summary>Yönetimde kapatılan ödeme yöntemleri (kart / mobil / havale) ödeme ekranında ve ödeme başlatmada.</summary>
public class PaymentMethodAvailabilityTests
{
    private static QuoteDto Quote(PaymentMethod method, bool card, bool mobile, bool bank, decimal amountToPay = 348) =>
        new(Guid.NewGuid(), method, [], 290, false, 0, 0, amountToPay, 0, false, 0, 1, 0, MobilePaymentAvailable: mobile)
        {
            CardPaymentAvailable = card,
            BankTransferAvailable = bank
        };

    [Fact]
    public void Card_is_offered_by_default()
    {
        Assert.True(new PriceList().CardPaymentEnabled);
        var q = Quote(PaymentMethod.Card, card: true, mobile: false, bank: false);
        Assert.Equal([PaymentMethod.Card], q.AvailableMethods);
        Assert.False(q.PaymentBlocked);
    }

    [Fact]
    public void Closed_card_falls_back_to_bank_transfer_then_mobile()
    {
        Assert.Equal(PaymentMethod.BankTransfer, Quote(PaymentMethod.Card, false, true, true).FallbackMethod);
        Assert.Equal(PaymentMethod.Mobile, Quote(PaymentMethod.Card, false, true, false).FallbackMethod);
        Assert.Equal([PaymentMethod.Mobile, PaymentMethod.BankTransfer], Quote(PaymentMethod.Card, false, true, true).AvailableMethods);
    }

    [Fact]
    public void Payment_is_blocked_only_when_there_is_something_to_pay_and_no_method_is_open()
    {
        var none = Quote(PaymentMethod.Card, false, false, false);
        Assert.Null(none.FallbackMethod);
        Assert.True(none.PaymentBlocked);
        // Tamamı puan / kampanyayla ödeniyorsa tahsilat yok: sipariş verilebilir.
        Assert.False(Quote(PaymentMethod.Card, false, false, false, amountToPay: 0).PaymentBlocked);
    }
}
