using MektupApp.Application.Letters;
using MektupApp.Domain.Letters;

namespace MektupApp.Web.Tests;

public class CustomerHistoryTests
{
    private static readonly DateTime T = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);
    private static StatusChangeDto H(LetterStatus s, string note, int min) => new(s, note, T.AddMinutes(min));

    private static List<StatusChangeDto> Delivered() =>
    [
        H(LetterStatus.Shipped, "Postaya verildi. Takip kodu: 2890091600047", 0),
        H(LetterStatus.Shipped, "PTT: Kabul Edildi (ÜMRANİYE/ÜMRANİYE)", 1),
        H(LetterStatus.Shipped, "PTT: Torbaya Eklendi (ÜMRANİYE/ÜMRANİYE)", 2),
        H(LetterStatus.Shipped, "PTT: Gönderinin Geliş Kaydı Yapıldı (ANADOLU YAKASI KİM/ANADOLU YAKASI KİM)", 3),
        H(LetterStatus.Shipped, "PTT: TORBAYA EKLENDİ (ANADOLU YAKASI KİM/ANADOLU YAKASI KİM)", 4),
        H(LetterStatus.Shipped, "PTT: Dağıtıcıya Verildi (DÜZCE DTM/DÜZCE DTM)", 5),
        H(LetterStatus.Shipped, "PTT: Teslim Edildi (DÜZCE DTM/DÜZCE DTM)", 6),
        H(LetterStatus.Delivered, "PTT: Teslim edildi (teslim alan: ENIS KUVRAĞ).", 6)
    ];

    [Fact]
    public void Hides_bag_movements_and_duplicate_delivery_and_masks_receiver()
    {
        var view = CustomerHistory.ForCustomer(Delivered());

        Assert.DoesNotContain(view, h => h.Note.Contains("orbaya", StringComparison.OrdinalIgnoreCase) || h.Note.Contains("ORBAYA"));
        Assert.Single(view, h => h.Note.Contains("Teslim", StringComparison.OrdinalIgnoreCase) && h.Note.Contains("edildi", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("PTT: Teslim edildi (teslim alan: E*** K***).", view[^1].Note);
        Assert.Equal(5, view.Count);
    }

    [Fact]
    public void Carrier_delivery_movement_stays_until_letter_is_delivered()
    {
        var shipped = Delivered().Take(7).ToList();
        var view = CustomerHistory.ForCustomer(shipped);
        Assert.Equal("PTT: Teslim Edildi (DÜZCE DTM/DÜZCE DTM)", view[^1].Note);
        Assert.Contains(view, h => h.Note.StartsWith("PTT: Dağıtıcıya"));
    }

    [Fact]
    public void Undelivered_movement_is_not_mistaken_for_delivery()
    {
        var view = CustomerHistory.ForCustomer([.. Delivered(), H(LetterStatus.Shipped, "PTT: Teslim Edilemedi (DÜZCE DTM)", 7)]);
        Assert.Contains(view, h => h.Note.Contains("Edilemedi"));
    }

    [Theory]
    [InlineData("Teslim edildi (teslim alan: Ayşe Yılmaz).", "Teslim edildi (teslim alan: A*** Y***).")]
    [InlineData("PTT: Teslim edildi (teslim alan: ENIS).", "PTT: Teslim edildi (teslim alan: E***).")]
    [InlineData("PTT: Teslim edildi.", "PTT: Teslim edildi.")]
    public void Masks_receiver_name_to_initials(string note, string expected) =>
        Assert.Equal(expected, CustomerHistory.MaskReceiver(note));

    [Fact]
    public void Last_movement_falls_back_to_previous_visible_one_when_hidden()
    {
        var history = Delivered().Take(5).ToList();
        var view = CustomerHistory.ForCustomer(history);

        var (text, at) = CustomerHistory.LastMovementForCustomer(
            "TORBAYA EKLENDİ (ANADOLU YAKASI KİM/ANADOLU YAKASI KİM)", T.AddMinutes(4), "PTT", view);
        Assert.Equal("Gönderinin Geliş Kaydı Yapıldı (ANADOLU YAKASI KİM/ANADOLU YAKASI KİM)", text);
        Assert.Equal(T.AddMinutes(3), at);

        Assert.Equal(("Kabul Edildi (X)", (DateTime?)T), CustomerHistory.LastMovementForCustomer("Kabul Edildi (X)", T, "PTT", view));
        Assert.Equal((null, null), CustomerHistory.LastMovementForCustomer(null, null, "PTT", view));
    }
}
