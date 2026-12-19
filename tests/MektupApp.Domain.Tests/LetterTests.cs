using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class LetterTests
{
    private static readonly PostalAddress Address = new("Atatürk Cad. No:1", "Nilüfer", "Bursa", "16110");

    [Fact]
    public void Date_on_envelope_is_off_by_default_and_uses_the_turkish_writing_day()
    {
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali", Address, new Recipient("Ayşe", RecipientType.Standard, null, Address));
        Assert.False(letter.DateOnEnvelope); // eski mektuplar ve seçimi göndermeyen istemciler için kapalı

        letter.ShowDateOnEnvelope(true);
        Assert.True(letter.DateOnEnvelope);
        // Taslakta zarf tarihi mektubun son güncellendiği gün.
        Assert.Equal(letter.UpdatedAt, letter.LastEditedAt);
        Assert.Equal(DateOnly.FromDateTime(TurkeyTime.FromUtc(letter.UpdatedAt)), letter.WrittenOn);

        letter.ShowDateOnEnvelope(false);
        Assert.False(letter.DateOnEnvelope);
    }

    [Fact]
    public void Inmate_father_name_and_ward_are_optional()
    {
        var none = new Recipient("Mehmet Demir", RecipientType.Inmate, "Sincan T Tipi", Address, " ", null);
        Assert.Null(none.FatherName);
        Assert.Null(none.Ward);
        Assert.Null(none.Note);

        var wardOnly = new Recipient("Mehmet Demir", RecipientType.Inmate, "Sincan T Tipi", Address, null, "B-12");
        Assert.Equal("Koğuş: B-12", wardOnly.Note);

        var r = new Recipient("Mehmet Demir", RecipientType.Inmate, null, Address, " Ali ", "B-12");
        Assert.Equal("Ali", r.FatherName);
        Assert.Equal("Baba adı: Ali · Koğuş: B-12", r.Note);
    }

    [Fact]
    public void Father_name_and_ward_are_ignored_for_other_types()
    {
        var r = new Recipient("Ayşe", RecipientType.Standard, null, Address, "Ali", "B-12");
        Assert.Null(r.FatherName);
        Assert.Null(r.Ward);
        Assert.Null(r.Note);
    }

    [Fact]
    public void Changing_address_keeps_inmate_details()
    {
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali Veli", Address,
            new Recipient("Mehmet Demir", RecipientType.Inmate, "Sincan T Tipi", Address, "Ali", "B-12"));
        letter.ChangeRecipientAddress(new PostalAddress("Adalet Mah.", "Sincan", "Ankara", null));
        Assert.Equal("Ali", letter.Recipient.FatherName);
        Assert.Equal("B-12", letter.Recipient.Ward);
        Assert.Equal("Sincan", letter.Recipient.Address.District);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Postal_code_is_optional(string? postal)
    {
        var a = new PostalAddress("Atatürk Cad. 1", "Nilüfer", "Bursa", postal);
        Assert.Equal("", a.PostalCode);
        Assert.Equal("Atatürk Cad. 1, Nilüfer / Bursa", a.ToString());
    }

    [Theory]
    [InlineData("1611")]
    [InlineData("16A10")]
    public void Postal_code_when_given_must_be_five_digits(string postal) =>
        Assert.Throws<DomainException>(() => new PostalAddress("Atatürk Cad. 1", "Nilüfer", "Bursa", postal));

    [Fact]
    public void Envelope_date_is_when_the_letter_left_draft_not_later_admin_updates()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        var paidAt = letter.History.Last().At;
        Assert.Equal(paidAt, letter.LastEditedAt);

        letter.AddInvoice("f.pdf", "fatura.pdf"); // sonraki yönetim işlemi tarihi değiştirmez
        Assert.Equal(paidAt, letter.LastEditedAt);
    }

    [Fact]
    public void Paid_letter_can_be_cancelled_only_by_admin()
    {
        var letter = NewDraft();
        Assert.True(letter.CanCustomerCancel);

        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        Assert.False(letter.CanCustomerCancel); // müşteri iptal edemez
        Assert.True(letter.CanCancel);          // yönetici iptal edebilir

        letter.Cancel("Müşteri telefonla istedi.");
        Assert.Equal(LetterStatus.Cancelled, letter.Status);
    }

    private static Letter NewDraft(string content = "Merhaba 😊")
    {
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali Veli", Address,
            new Recipient("Ayşe Yılmaz", RecipientType.Standard, null, Address));
        letter.WriteContent(content);
        return letter;
    }

    [Fact]
    public void Order_number_is_set_in_draft_and_fixed_after_payment()
    {
        var letter = NewDraft();
        Assert.Equal(OrderNumber.Legacy(letter.Id), letter.OrderNo); // servis vermeden önce de boş değil

        letter.AssignOrderNo("sy548640");
        Assert.Equal("SY548640", letter.OrderNo);
        Assert.Throws<DomainException>(() => letter.AssignOrderNo("SY-54"));
        Assert.Throws<DomainException>(() => letter.AssignOrderNo("SY5486401"));

        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        Assert.Throws<DomainException>(() => letter.AssignOrderNo("AB123456"));
        Assert.Equal("SY548640", letter.OrderNo);
    }

    [Fact]
    public void Invoice_can_only_be_attached_to_a_paid_order()
    {
        var letter = NewDraft();
        Assert.False(letter.CanAttachInvoice);
        Assert.Throws<DomainException>(() => letter.AddInvoice("f.pdf", "fatura.pdf"));

        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        var invoice = letter.AddInvoice("f.pdf", "fatura.pdf");
        Assert.True(invoice.IsPdf);
        Assert.Single(letter.Invoices);
        // Müşteriye bildirim için olay.
        Assert.Contains(letter.DomainEvents, e => e is LetterInvoiceAdded a && a.InvoiceId == invoice.Id && a.CustomerId == letter.CustomerId);
        Assert.Equal("XML", letter.AddInvoice("x.xml", "e-fatura.XML").Format);
        Assert.Equal("HTML", letter.AddInvoice("h.html", "e-arsiv.html").Format);
        letter.RemoveInvoice(letter.Invoices.Last().Id);
        letter.RemoveInvoice(letter.Invoices.Last().Id);

        // Fatura eklemek siparişin durumunu değiştirmez.
        Assert.Equal(LetterStatus.Paid, letter.Status);
        letter.StartProduction();
        letter.Ship("RR123456789TR");
        letter.AddInvoice("f2.png", "iade.png");
        Assert.Equal(2, letter.Invoices.Count);

        Assert.Same(invoice, letter.RemoveInvoice(invoice.Id));
        Assert.Single(letter.Invoices);
        Assert.Throws<DomainException>(() => letter.RemoveInvoice(invoice.Id));
    }

    [Fact]
    public void Invoice_count_is_limited()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        for (var i = 0; i < Letter.MaxInvoices; i++) letter.AddInvoice($"f{i}.pdf", "fatura.pdf");
        Assert.Throws<DomainException>(() => letter.AddInvoice("x.pdf", "x.pdf"));
    }

    [Fact]
    public void Several_invoices_are_added_together_with_a_single_notification()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        letter.ClearDomainEvents();

        var added = letter.AddInvoices([("a.pdf", "fatura.pdf"), ("b.xml", "e-fatura.xml"), ("c.png", "dekont.png")]);

        Assert.Equal(3, added.Count);
        Assert.Equal(3, letter.Invoices.Count);
        Assert.Single(letter.DomainEvents.OfType<LetterInvoiceAdded>());

        // Sınırı aşan seçim: hiçbiri eklenmez.
        var tooMany = Enumerable.Range(0, Letter.MaxInvoices - 2).Select(i => ($"f{i}.pdf", "fatura.pdf")).ToList();
        Assert.Throws<DomainException>(() => letter.AddInvoices(tooMany));
        Assert.Equal(3, letter.Invoices.Count);
    }

    [Fact]
    public void Soldier_recipient_requires_unit_detail()
    {
        Assert.Throws<DomainException>(() => new Recipient("Mehmet", RecipientType.Soldier, null, Address));
    }

    [Fact]
    public void Empty_letter_cannot_be_paid()
    {
        var letter = NewDraft("   ");
        Assert.Throws<DomainException>(() => letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF"));
    }

    [Fact]
    public void Paid_letter_cannot_be_edited_but_address_can_change()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");

        Assert.Throws<DomainException>(() => letter.WriteContent("değişti"));
        letter.ChangeRecipientAddress(new PostalAddress("Yeni Sok. 5", "Kadıköy", "İstanbul", "34710"));
        Assert.Equal("İstanbul", letter.Recipient.Address.City);
        Assert.Contains(letter.DomainEvents, e => e is LetterPaid);
    }

    [Fact]
    public void Admin_changes_both_addresses_until_shipped_and_logs_history()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        letter.StartProduction();
        var historyBefore = letter.History.Count;

        letter.ChangeDeliveryInfoByAdmin(new PostalAddress("Yeni Sok. 5", "Kadıköy", "İstanbul", null),
            new PostalAddress("İade Cad. 9", "Çankaya", "Ankara", null));

        Assert.Equal("Kadıköy", letter.Recipient.Address.District);
        Assert.Equal("Çankaya", letter.SenderAddress.District);
        Assert.Equal(LetterStatus.InProduction, letter.Status);
        Assert.Equal(historyBefore + 1, letter.History.Count);
        Assert.Equal("Alıcı adresi, gönderen adresi yönetici tarafından güncellendi.", letter.History.Last().Note);

        // Değişiklik yoksa geçmişe yeni kayıt düşmez.
        letter.ChangeDeliveryInfoByAdmin(letter.Recipient.Address, letter.SenderAddress);
        Assert.Equal(historyBefore + 1, letter.History.Count);

        letter.ChangeDeliveryInfoByAdmin(letter.Recipient.Address, new PostalAddress("Başka Sok. 1", "Çankaya", "Ankara", null));
        Assert.Equal("Gönderen adresi yönetici tarafından güncellendi.", letter.History.Last().Note);

        letter.Ship("RR123456789TR");
        Assert.Throws<DomainException>(() => letter.ChangeDeliveryInfoByAdmin(Address, Address));
    }

    [Fact]
    public void Admin_changes_inmate_father_name_and_ward()
    {
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali Veli", Address,
            new Recipient("Mehmet Demir", RecipientType.Inmate, "Sincan T Tipi", Address, "Ali", "B-12"));
        letter.WriteContent("Merhaba");
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");

        letter.ChangeDeliveryInfoByAdmin(letter.Recipient.Address, letter.SenderAddress, "Sincan T Tipi", " Hasan ", "C-3");

        Assert.Equal("Hasan", letter.Recipient.FatherName);
        Assert.Equal("C-3", letter.Recipient.Ward);
        Assert.Equal("Sincan T Tipi", letter.Recipient.Detail);
        Assert.Equal("Baba adı, koğuş numarası yönetici tarafından güncellendi.", letter.History.Last().Note);

        // Yanlış cezaevi: kurum adı ve adres birlikte değişir.
        letter.ChangeDeliveryInfoByAdmin(new PostalAddress("Kandıra Yolu", "Kandıra", "Kocaeli", null), letter.SenderAddress,
            "Kocaeli F Tipi", "Hasan", "C-3");
        Assert.Equal("Kocaeli F Tipi", letter.Recipient.Detail);
        Assert.Equal("Kandıra", letter.Recipient.Address.District);
        Assert.Equal("Cezaevi adı, alıcı adresi yönetici tarafından güncellendi.", letter.History.Last().Note);

        // Boş bırakılırsa silinir.
        letter.ChangeDeliveryInfoByAdmin(letter.Recipient.Address, letter.SenderAddress, "Kocaeli F Tipi", null, "");
        Assert.Null(letter.Recipient.FatherName);
        Assert.Null(letter.Recipient.Ward);
    }

    [Fact]
    public void Customer_address_change_to_another_prison_updates_institution()
    {
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali Veli", Address,
            new Recipient("Mehmet Demir", RecipientType.Inmate, "Marmara 4 Nolu L Tipi", Address, "Ali", "B-12"));
        letter.WriteContent("Merhaba");
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");

        letter.ChangeRecipientAddress(new PostalAddress("Cezaevi Cad. No: 2", "Yayladağı", "Hatay", null), "Hatay Açık Ceza İnfaz Kurumu");

        Assert.Equal("Hatay Açık Ceza İnfaz Kurumu", letter.Recipient.Detail);
        Assert.Equal("Ali", letter.Recipient.FatherName);
        Assert.Equal("B-12", letter.Recipient.Ward);
        Assert.Equal("Alıcı cezaevi ve adresi güncellendi (Hatay Açık Ceza İnfaz Kurumu).", letter.History.Last().Note);

        // Listede olmayan adres: kurum adı korunur.
        letter.ChangeRecipientAddress(new PostalAddress("Başka Sok. 1", "Antakya", "Hatay", null));
        Assert.Equal("Hatay Açık Ceza İnfaz Kurumu", letter.Recipient.Detail);
        Assert.Equal("Alıcı adresi güncellendi.", letter.History.Last().Note);

        // Müşteri baba adı ve koğuşu da değiştirir; boş koğuş silinir.
        letter.ChangeRecipientAddress(letter.Recipient.Address, null, (" Hasan ", ""));
        Assert.Equal("Hasan", letter.Recipient.FatherName);
        Assert.Null(letter.Recipient.Ward);
        Assert.Equal("Hatay Açık Ceza İnfaz Kurumu", letter.Recipient.Detail);
        Assert.Equal("Alıcı adresi güncellendi; baba adı ve koğuş numarası değiştirildi.", letter.History.Last().Note);
    }

    [Fact]
    public void Customer_inmate_note_is_ignored_for_other_recipients()
    {
        var letter = NewDraft();
        letter.ChangeRecipientAddress(letter.Recipient.Address, null, ("Hasan", "C-3"));
        Assert.Null(letter.Recipient.FatherName);
        Assert.Null(letter.Recipient.Ward);
    }

    [Fact]
    public void Admin_change_ignores_inmate_fields_for_other_recipients()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        var historyBefore = letter.History.Count;

        var detail = letter.Recipient.Detail;
        letter.ChangeDeliveryInfoByAdmin(letter.Recipient.Address, letter.SenderAddress, "Sincan T Tipi", "Hasan", "C-3");

        Assert.Equal(detail, letter.Recipient.Detail);
        Assert.Null(letter.Recipient.FatherName);
        Assert.Null(letter.Recipient.Ward);
        Assert.Equal(historyBefore, letter.History.Count);
    }

    [Fact]
    public void Full_lifecycle_raises_shipped_event_and_blocks_address_change()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        letter.StartProduction();
        letter.Ship("rr123456789tr");

        Assert.Equal("RR123456789TR", letter.TrackingCode);
        Assert.Contains(letter.DomainEvents, e => e is LetterShipped);
        Assert.Throws<DomainException>(() => letter.ChangeRecipientAddress(Address));
        Assert.Throws<DomainException>(() => letter.Cancel("vazgeçtim"));

        letter.MarkDelivered();
        Assert.Equal(LetterStatus.Delivered, letter.Status);
    }

    [Fact]
    public void Cannot_ship_before_production()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        Assert.Throws<DomainException>(() => letter.Ship("RR123456789TR"));
    }

    [Fact]
    public void Photo_limit_is_enforced()
    {
        var letter = NewDraft();
        for (var i = 0; i < Letter.MaxPhotos; i++) letter.AddPhoto($"k{i}.jpg", "a.jpg");
        Assert.Throws<DomainException>(() => letter.AddPhoto("x.jpg", "x.jpg"));
    }

    [Fact]
    public void Pricing_adds_extras_and_mobile_surcharge()
    {
        var letter = NewDraft(new string('a', 83 * 56)); // Klasik/Orta: 56 satır = 25 + 30 + 1 → 3 sayfa
        letter.ChangeStyle(LetterStyle.Default with { Paper = "Pink" });
        letter.ChooseScent(new LetterScent(Guid.NewGuid(), "Lavanta"));
        letter.SetPostcards([new Postcard(Guid.NewGuid(), "Gül Bahçesi", "Aşk")]);
        letter.AddPhoto("k.jpg", "a.jpg");

        var policy = new LetterPricingPolicy();
        var prices = new PriceList();
        // 290 + 2*30 + 20 + 35 + 15 + 40 = 460
        Assert.Equal(460m, policy.Calculate(letter, PaymentMethod.Card, prices).Total.Amount);
        Assert.Equal(598m, policy.Calculate(letter, PaymentMethod.Mobile, prices).Total.Amount);
    }

    [Fact]
    public void Documents_are_limited_priced_and_locked_after_payment()
    {
        var letter = NewDraft();
        var first = letter.AddDocument("d0.pdf", "dilekçe.pdf");
        Assert.True(first.IsPdf);
        for (var i = 1; i < Letter.MaxDocuments; i++) letter.AddDocument($"d{i}.png", "belge.png");
        Assert.Throws<DomainException>(() => letter.AddDocument("x.pdf", "x.pdf"));

        letter.RemoveDocument(first.Id);
        Assert.Equal(Letter.MaxDocuments - 1, letter.Documents.Count);
        Assert.Throws<DomainException>(() => letter.RemoveDocument(Guid.NewGuid()));

        // 290 + (sınır − 1) belge × 1 sayfa × 25 (görseller 1 sayfa)
        var remaining = Letter.MaxDocuments - 1;
        var total = 290m + remaining * 25m;
        var breakdown = new LetterPricingPolicy().Calculate(letter, PaymentMethod.Card, new PriceList());
        Assert.Contains(breakdown.Lines, l => l.Description == $"Belge × {remaining} ({remaining} sayfa)" && l.Amount.Amount == remaining * 25m);
        Assert.Equal(total, breakdown.Total.Amount);

        letter.MarkPaid(new Money(total), PaymentMethod.Card, "REF");
        Assert.Throws<DomainException>(() => letter.AddDocument("y.pdf", "y.pdf"));
    }

    [Fact]
    public void Pricing_settings_reject_invalid_prices()
    {
        var settings = PricingSettings.Create(new PriceList());
        Assert.Throws<DomainException>(() => settings.Update(new PriceList { BasePrice = 0 }, "admin"));
        Assert.Throws<DomainException>(() => settings.Update(new PriceList { MobilePaymentSurchargeRate = 1.5m }, "admin"));
        Assert.Throws<DomainException>(() => settings.Update(new PriceList { Document = -1 }, "admin"));

        settings.Update(new PriceList { BasePrice = 320 }, "admin");
        Assert.Equal(320, settings.Prices.BasePrice);
    }

    [Fact]
    public void Paid_letter_records_payment_time()
    {
        var letter = NewDraft();
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        Assert.NotNull(letter.PaidAt);
    }
}
