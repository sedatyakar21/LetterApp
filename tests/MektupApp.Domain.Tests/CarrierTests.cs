using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class CarrierTests
{
    private static Letter ShippableLetter()
    {
        var address = new PostalAddress("Atatürk Cad. 1", "Nilüfer", "Bursa", "16110");
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali", address, new Recipient("Ayşe", RecipientType.Standard, null, address));
        letter.WriteContent("Merhaba");
        letter.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        letter.StartProduction();
        return letter;
    }

    [Theory]
    [InlineData(47312482, 9)]   // UPU S10 standardındaki örnek: RA473124829GB
    [InlineData(12345678, 5)]
    [InlineData(0, 5)]
    public void S10_check_digit_follows_upu_standard(long serial, int expected)
    {
        Assert.Equal(expected, TrackingCode.S10CheckDigit(serial));
    }

    [Fact]
    public void Builds_valid_s10_barcode()
    {
        Assert.Equal("RA473124829GB", TrackingCode.BuildS10("RA", 47312482, "GB"));
    }

    [Theory]
    [InlineData(400638133393, 1)]   // bilinen EAN-13 örneği: 4006381333931
    [InlineData(279199410000, 2)]   // PTT aralığının ilk barkodu
    [InlineData(0, 0)]
    public void Ptt13_check_digit_follows_ean13_rule(long serial, int expected)
    {
        Assert.Equal(expected, TrackingCode.Ptt13CheckDigit(serial));
    }

    [Fact]
    public void Builds_13_digit_ptt_barcode()
    {
        Assert.Equal("2791994100002", TrackingCode.BuildPtt13(279199410000));
        Assert.Throws<DomainException>(() => TrackingCode.Ptt13CheckDigit(1_000_000_000_000));
    }

    [Theory]
    [InlineData("rr123456789tr", "RR123456789TR")]
    [InlineData("KP 12345678901", "KP12345678901")]
    [InlineData("279 1994 100002", "2791994100002")]
    public void Accepts_s10_and_cargo_barcodes(string input, string expected)
    {
        Assert.Equal(expected, TrackingCode.Normalize(input));
    }

    [Fact]
    public void Rejects_invalid_barcode()
    {
        Assert.Throws<DomainException>(() => TrackingCode.Normalize("ABC123"));
    }

    [Fact]
    public void Carrier_shipment_can_be_cancelled_before_any_movement_and_shipped_again()
    {
        var letter = ShippableLetter();
        letter.Ship("2791994100002", "PTT", "MEKTUP-1");
        Assert.True(letter.CanCancelCarrierShipment);

        letter.CancelCarrierShipment();

        Assert.Equal(LetterStatus.InProduction, letter.Status);
        Assert.Null(letter.TrackingCode);
        Assert.Null(letter.Carrier);
        Assert.Null(letter.CarrierReference);
        Assert.Contains(letter.History, h => h.Note!.Contains("PTT kaydı iptal edildi (takip kodu 2791994100002)"));

        letter.Ship("2791994100019", "PTT", "MEKTUP-2");
        Assert.Equal("2791994100019", letter.TrackingCode);
        Assert.Equal("MEKTUP-2", letter.CarrierReference);
    }

    [Fact]
    public void Carrier_shipment_cannot_be_cancelled_after_a_movement_or_without_carrier_record()
    {
        var moved = ShippableLetter();
        moved.Ship("2791994100002", "PTT", "MEKTUP-1");
        moved.RecordCarrierUpdate("KABUL EDİLDİ", DateTime.UtcNow);
        Assert.False(moved.CanCancelCarrierShipment);
        Assert.Throws<DomainException>(moved.CancelCarrierShipment);

        var manual = ShippableLetter();
        manual.Ship("RR123456789TR");
        Assert.False(manual.CanCancelCarrierShipment);
        Assert.Throws<DomainException>(manual.CancelCarrierShipment);

        Assert.Throws<DomainException>(ShippableLetter().CancelCarrierShipment); // taşıyıcı kaydı yok
    }

    [Fact]
    public void Tracking_number_is_taken_during_production_and_letter_is_shipped_later()
    {
        var letter = ShippableLetter();
        letter.RegisterCarrierShipment("2791994100002", "PTT", "MEKTUP-1");

        // Takip numarası alındı ama mektup hâlâ basımda; müşteriye "postaya verildi" gitmez.
        Assert.Equal(LetterStatus.InProduction, letter.Status);
        Assert.Equal(("2791994100002", "PTT", "MEKTUP-1"), (letter.TrackingCode, letter.Carrier, letter.CarrierReference));
        Assert.True(letter.HasCarrierRegistration);
        Assert.DoesNotContain(letter.DomainEvents, e => e is LetterShipped);
        Assert.Contains(letter.History, h => h.Status == LetterStatus.InProduction && h.Note!.Contains("takip numarası alındı: 2791994100002"));
        Assert.False(letter.CanChangeAddress);
        Assert.Throws<DomainException>(() => letter.RegisterCarrierShipment("2791994100019", "PTT", "MEKTUP-2")); // zaten var
        Assert.Throws<DomainException>(() => letter.Ship("RR123456789TR")); // elle barkod: önce kayıt iptal edilmeli

        letter.ShipRegistered();

        Assert.Equal(LetterStatus.Shipped, letter.Status);
        Assert.Equal("2791994100002", letter.TrackingCode);
        Assert.Contains(letter.DomainEvents, e => e is LetterShipped s && s.TrackingCode == "2791994100002");
        Assert.Contains(letter.History, h => h.Status == LetterStatus.Shipped && h.Note == "Postaya verildi. Takip kodu: 2791994100002");
    }

    [Fact]
    public void Ship_registered_requires_a_tracking_number_and_production_status()
    {
        Assert.Throws<DomainException>(ShippableLetter().ShipRegistered); // takip numarası yok
        var address = new PostalAddress("Atatürk Cad. 1", "Nilüfer", "Bursa", "16110");
        var draft = Letter.CreateDraft(Guid.NewGuid(), "Ali", address, new Recipient("Ayşe", RecipientType.Standard, null, address));
        Assert.Throws<DomainException>(() => draft.RegisterCarrierShipment("2791994100002", "PTT", "M")); // taslak

        var paid = ShippableLetter();
        paid.RegisterCarrierShipment("2791994100002", "PTT", "MEKTUP-1");
        paid.ShipRegistered();
        Assert.Throws<DomainException>(paid.ShipRegistered); // zaten kargoda
    }

    [Fact]
    public void Carrier_registration_can_be_cancelled_while_in_production()
    {
        var letter = ShippableLetter();
        letter.RegisterCarrierShipment("2791994100002", "PTT", "MEKTUP-1");
        Assert.True(letter.CanCancelCarrierShipment);

        letter.CancelCarrierShipment();

        Assert.Equal(LetterStatus.InProduction, letter.Status);
        Assert.Null(letter.TrackingCode);
        Assert.Null(letter.Carrier);
        Assert.True(letter.CanChangeAddress);
        Assert.Contains(letter.History, h => h.Status == LetterStatus.InProduction && h.Note!.Contains("PTT kaydı iptal edildi (takip kodu 2791994100002)"));

        letter.RegisterCarrierShipment("2791994100019", "PTT", "MEKTUP-2");
        Assert.Equal("2791994100019", letter.TrackingCode);
    }

    [Fact]
    public void Ship_with_carrier_records_reference_and_movements_are_deduplicated()
    {
        var letter = ShippableLetter();
        letter.Ship("RA473124829GB", "PTT", "MEKTUP-20261106-ABC");

        Assert.Equal("PTT", letter.Carrier);
        Assert.Equal("MEKTUP-20261106-ABC", letter.CarrierReference);

        var at = new DateTime(2026, 11, 6, 10, 0, 0, DateTimeKind.Utc);
        Assert.True(letter.RecordCarrierUpdate("KABUL EDİLDİ", at));
        Assert.False(letter.RecordCarrierUpdate("KABUL EDİLDİ", at));
        Assert.True(letter.RecordCarrierUpdate("DAĞITIMA ÇIKARILDI", at.AddHours(5)));
        Assert.Contains(letter.History, h => h.Note == "PTT: DAĞITIMA ÇIKARILDI");

        letter.MarkDelivered("PTT: TESLİM EDİLDİ (Ayşe)");
        Assert.Equal(LetterStatus.Delivered, letter.Status);
        Assert.Throws<DomainException>(() => letter.RecordCarrierUpdate("x", null));
    }

    [Fact]
    public void Carrier_movement_is_written_on_its_own_day_at_the_query_time()
    {
        var letter = ShippableLetter();
        letter.Ship("2791994100002", "PTT", "MEKTUP-1");

        // Dünkü hareket bugün sorgulandı: gün servisten, saat sorgudan.
        var movedAt = TurkeyTime.ToUtc(TurkeyTime.Now.Date.AddDays(-1)); // yalnızca gün (TR 00:00)
        letter.RecordCarrierUpdate("Kabul Edildi", movedAt);

        var entry = letter.History.Single(h => h.Note == "PTT: Kabul Edildi");
        var expected = TurkeyTime.ToUtc(TurkeyTime.FromUtc(movedAt).Date + TurkeyTime.Now.TimeOfDay);
        Assert.Equal(TurkeyTime.FromUtc(movedAt).Date, TurkeyTime.FromUtc(entry.At).Date);
        Assert.InRange(entry.At, expected.AddMinutes(-1), expected.AddMinutes(1));
    }

    [Fact]
    public void Carrier_movement_without_or_with_future_date_uses_the_query_time()
    {
        var now = new DateTime(2026, 12, 24, 8, 38, 0, DateTimeKind.Utc);
        Assert.Equal(now, Letter.CarrierMovementHistoryTime(null, now));
        Assert.Equal(now, Letter.CarrierMovementHistoryTime(now.AddHours(2), now));
        // Yalnızca gün gelen 23.12 (TR 00:00) hareketi, 24.12 11:38 (TR) sorgusu → 23.12 11:38 (TR).
        Assert.Equal(new DateTime(2026, 12, 23, 8, 38, 0, DateTimeKind.Utc),
            Letter.CarrierMovementHistoryTime(new DateTime(2026, 12, 22, 21, 0, 0, DateTimeKind.Utc), now));
        // Saatiyle gelen 23.12 01:00 (TR) hareketi kendi saatiyle yazılır.
        Assert.Equal(new DateTime(2026, 12, 22, 22, 0, 0, DateTimeKind.Utc),
            Letter.CarrierMovementHistoryTime(new DateTime(2026, 12, 22, 22, 0, 0, DateTimeKind.Utc), now));
    }

    [Fact]
    public void Manual_movements_are_written_at_their_own_time_and_latest_wins()
    {
        var letter = ShippableLetter();
        Assert.Throws<DomainException>(() => letter.AddManualMovement("Kabul edildi", null, DateTime.UtcNow));

        letter.Ship("RR123456789TR");
        var later = DateTime.UtcNow.AddHours(-1);
        var earlier = later.AddHours(-5);
        letter.AddManualMovement("Dağıtıma çıkarıldı", "Bursa PİM", later);
        letter.AddManualMovement("Kabul edildi", null, earlier);

        Assert.Equal("Dağıtıma çıkarıldı (Bursa PİM)", letter.CarrierLastMovement);
        Assert.Equal(later, letter.CarrierLastMovementAt);
        Assert.Contains(letter.History, h => h.Note == "Posta: Kabul edildi" && h.At == earlier);
        Assert.Throws<DomainException>(() => letter.AddManualMovement("x", null, DateTime.UtcNow.AddHours(2)));
        Assert.Throws<DomainException>(() => letter.AddManualMovement(" ", null, DateTime.UtcNow));
    }

    [Fact]
    public void Tracking_code_can_be_corrected_only_while_shipped()
    {
        var letter = ShippableLetter();
        Assert.Throws<DomainException>(() => letter.CorrectTrackingCode("RR123456789TR"));

        letter.Ship("RR123456789TR");
        letter.CorrectTrackingCode("rr 987654321 tr");
        Assert.Equal("RR987654321TR", letter.TrackingCode);
        Assert.Contains(letter.History, h => h.Note == "Takip kodu güncellendi: RR987654321TR");
        Assert.Throws<DomainException>(() => letter.CorrectTrackingCode("ABC"));
    }
}
