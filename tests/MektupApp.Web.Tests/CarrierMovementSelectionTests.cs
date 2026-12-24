using MektupApp.Application.Abstractions;
using MektupApp.Application.Letters;

namespace MektupApp.Web.Tests;

/// <summary>PTT yalnızca gün gönderir: aynı güne ait hareketler sıralarına göre seçilmeli, zamana göre değil.</summary>
public class CarrierMovementSelectionTests
{
    private static readonly DateTime Day1 = new(2026, 12, 22, 21, 0, 0, DateTimeKind.Utc); // 23.12 (TR)
    private static readonly DateTime Day2 = Day1.AddDays(1);

    private static readonly CarrierMovement Accepted = new(Day1, "Kabul Edildi", "ÜMRANİYE");
    private static readonly CarrierMovement Bagged = new(Day1, "Torbaya Eklendi", "ÜMRANİYE");
    private static readonly CarrierMovement Sent = new(Day1, "Gönderildi", "ÜMRANİYE");
    private static readonly CarrierMovement Arrived = new(Day2, "Kabul Edildi", "KADIKÖY");

    private static IReadOnlyList<CarrierMovement> Select(IReadOnlyList<CarrierMovement> all, string? lastText, DateTime? lastAt) =>
        CarrierShippingService.NewMovements(all, lastText, lastAt);

    [Fact]
    public void First_query_takes_every_movement()
    {
        Assert.Equal([Accepted, Bagged], Select([Accepted, Bagged], null, null));
    }

    [Fact]
    public void Later_movements_of_the_same_day_are_not_skipped()
    {
        // Sabah yalnızca "Kabul Edildi" vardı; akşam sorgusunda aynı güne ait iki hareket daha geldi.
        Assert.Equal([Bagged, Sent], Select([Accepted, Bagged, Sent], "Kabul Edildi (ÜMRANİYE)", Day1));
        Assert.Equal([Sent, Arrived], Select([Accepted, Bagged, Sent, Arrived], "Torbaya Eklendi (ÜMRANİYE)", Day1));
    }

    [Fact]
    public void Nothing_new_when_the_last_movement_is_already_recorded()
    {
        Assert.Empty(Select([Accepted, Bagged], "Torbaya Eklendi (ÜMRANİYE)", Day1));
    }

    [Fact]
    public void Unknown_last_movement_falls_back_to_newer_days_or_the_latest()
    {
        // Son hareket elle girilmişse (PTT listesinde yok) yalnızca daha yeni günler alınır.
        Assert.Equal([Arrived], Select([Accepted, Bagged, Arrived], "Elle girilen", Day1));
        Assert.Equal([Bagged], Select([Accepted, Bagged], "Elle girilen", Day2));
    }
}
