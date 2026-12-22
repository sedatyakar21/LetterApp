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

        Assert.Throws<DomainException>(ShippableLetter().CancelCarrierShipment); // henüz postada değil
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
