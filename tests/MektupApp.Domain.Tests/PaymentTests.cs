using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Loyalty;
using MektupApp.Domain.Payments;

namespace MektupApp.Domain.Tests;

public class PaymentTests
{
    private static Letter Draft()
    {
        var address = new PostalAddress("Atatürk Cad. 1", "Nilüfer", "Bursa", "16110");
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali", address, new Recipient("Ayşe", RecipientType.Standard, null, address));
        letter.WriteContent("Merhaba");
        return letter;
    }

    private static Payment Start(Letter l, decimal amount = 290) =>
        Payment.Start(l.Id, l.CustomerId, "PayTR", PaymentMethod.Card, amount, 0, 0, 29, null, 0);

    [Fact]
    public void Invoice_flag_is_only_for_succeeded_payments_and_records_time()
    {
        var p = Start(Draft());
        Assert.Throws<DomainException>(() => p.SetInvoiceIssued(true));

        p.Succeed(290, isTest: false);
        Assert.False(p.InvoiceIssued);
        p.SetInvoiceIssued(true);
        Assert.True(p.InvoiceIssued);
        Assert.NotNull(p.InvoiceIssuedAt);

        p.SetInvoiceIssued(false);
        Assert.False(p.InvoiceIssued);
        Assert.Null(p.InvoiceIssuedAt);

        var failed = Start(Draft());
        failed.Fail("Red");
        Assert.Throws<DomainException>(() => failed.SetInvoiceIssued(true));
    }

    [Fact]
    public void Merchant_oid_is_alphanumeric_and_unique()
    {
        var l = Draft();
        var a = Start(l);
        var b = Start(l);
        Assert.Matches("^[A-Za-z0-9]{1,64}$", a.MerchantOid);
        Assert.NotEqual(a.MerchantOid, b.MerchantOid);
    }

    [Fact]
    public void Letter_is_locked_while_payment_is_pending_and_paid_by_matching_payment()
    {
        var l = Draft();
        var p = Start(l);
        l.BeginPayment(p.MerchantOid);

        Assert.Equal(LetterStatus.AwaitingPayment, l.Status);
        Assert.Throws<DomainException>(() => l.WriteContent("değişti"));
        Assert.Throws<DomainException>(() => l.MarkPaid(new Money(290), PaymentMethod.Card, "BASKA-ODEME"));

        p.Succeed(290, isTest: true);
        l.MarkPaid(new Money(p.Amount), p.Method, p.MerchantOid, pointsToEarn: p.PointsToEarn);
        Assert.Equal(LetterStatus.Paid, l.Status);
        Assert.Equal(p.MerchantOid, l.PaymentReference);
    }

    [Fact]
    public void Card_payment_keeps_letter_as_draft_until_paid()
    {
        var l = Draft();
        var p = Start(l);
        l.AttachCardPayment(p.MerchantOid);

        // Ödeme formu açıkken mektup taslak kalır.
        Assert.Equal(LetterStatus.Draft, l.Status);
        Assert.True(l.HasOpenPayment(p.MerchantOid));
        Assert.False(l.HasOpenPayment("BASKA-ODEME"));

        p.Succeed(290, isTest: true);
        l.MarkPaid(new Money(p.Amount), p.Method, p.MerchantOid, pointsToEarn: p.PointsToEarn);
        Assert.Equal(LetterStatus.Paid, l.Status);
    }

    [Fact]
    public void Unpaid_card_attempt_leaves_a_plain_draft_without_history()
    {
        var l = Draft();
        var historyBefore = l.History.Count;
        var p = Start(l);
        l.AttachCardPayment(p.MerchantOid);

        p.Expire();
        l.AbandonPayment("Ödeme süresi doldu.");

        Assert.Equal(LetterStatus.Draft, l.Status);
        Assert.Null(l.PaymentReference);
        Assert.False(l.HasOpenPayment(p.MerchantOid));
        Assert.Equal(historyBefore, l.History.Count); // "Ödeme Bekleniyor" gidiş-dönüşü kayda geçmez
    }

    [Fact]
    public void Any_change_while_card_form_is_open_invalidates_that_payment()
    {
        var address = new PostalAddress("Atatürk Cad. 1", "Nilüfer", "Bursa", "16110");
        var changes = new Action<Letter>[]
        {
            l => l.WriteContent("Merhaba, biraz daha yazdım"),
            l => l.WriteFormattedContent("<p>Merhaba <b>canım</b></p>"),
            l => l.AddPhoto("foto-1", "tatil.jpg"),
            l => l.AddDocument("belge-1", "dilekce.pdf", 3),
            l => l.ChangeStyle(l.Style),
            l => l.ChooseScent(null),
            l => l.SetPostcards(null),
            l => l.UpdateEnvelope("Ali", address, new Recipient("Ayşe", RecipientType.Standard, null, address)),
        };
        foreach (var change in changes)
        {
            var l = Draft();
            var p = Start(l);
            l.AttachCardPayment(p.MerchantOid);

            change(l);

            // Eski tutarla açılan formdan gelen ödeme artık bu mektubu ödeyemez (servis iade eder).
            Assert.False(l.HasOpenPayment(p.MerchantOid));
            Assert.Null(l.PaymentReference);
            Assert.Equal(LetterStatus.Draft, l.Status);
        }
    }

    [Fact]
    public void Deleted_draft_no_longer_accepts_its_card_payment()
    {
        var l = Draft();
        var p = Start(l);
        l.AttachCardPayment(p.MerchantOid);
        l.Delete();
        Assert.False(l.HasOpenPayment(p.MerchantOid)); // geç gelen ödeme iade edilir
    }

    [Fact]
    public void Failed_payment_returns_letter_to_draft()
    {
        var l = Draft();
        var p = Start(l);
        l.BeginPayment(p.MerchantOid);

        p.Fail("Yetersiz bakiye");
        l.AbandonPayment("Ödeme başarısız: Yetersiz bakiye");

        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Equal(LetterStatus.Draft, l.Status);
        l.WriteContent("tekrar düzenlenebilir");
    }

    [Fact]
    public void Payment_result_is_applied_only_once_and_short_payment_rejected()
    {
        var p = Start(Draft());
        Assert.Throws<DomainException>(() => p.Succeed(100, false));
        p.Succeed(305.50m, false); // taksit farkıyla fazla tahsilat kabul
        Assert.Throws<DomainException>(() => p.Fail("geç gelen hata"));
        Assert.Equal(305.50m, p.PaidTotal);
    }

    [Fact]
    public void Late_success_after_expiry_is_recorded_for_refund()
    {
        var p = Start(Draft());
        p.Expire();
        p.RecordLateSuccess(290, false);

        Assert.Equal(PaymentStatus.Succeeded, p.Status);
        Assert.Equal(290m, p.RefundableAmount);
        p.MarkRefunded(290);
        Assert.Equal(0m, p.RefundableAmount);
    }

    [Fact]
    public void Points_can_be_spent_again_after_failed_payment_refund()
    {
        var account = LoyaltyAccount.Open(Guid.NewGuid());
        account.Adjust(100, "test");
        var letterId = Guid.NewGuid();

        account.Spend(letterId, 40);
        Assert.Throws<DomainException>(() => account.Spend(letterId, 10)); // açık harcama varken
        account.RefundSpent(letterId, "Ödeme tamamlanmadı");
        Assert.Equal(100m, account.Balance);

        account.Spend(letterId, 60);               // yeni deneme
        Assert.Equal(40m, account.Balance);
        account.RefundSpent(letterId);              // iptal: son harcama iade
        account.RefundSpent(letterId);              // ikinci çağrı etkisiz
        Assert.Equal(100m, account.Balance);
    }
}
