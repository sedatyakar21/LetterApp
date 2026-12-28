using MektupApp.Application.Abstractions;
using MektupApp.Application.Letters;

namespace MektupApp.Web.Tests;

/// <summary>
/// PTT yalnızca gün gönderir ve hareket sırası güvenilir değildir: yeni hareketler geçmişte aynı gün aynı metinle
/// kayıt olup olmadığına göre seçilir.
/// </summary>
public class CarrierMovementSelectionTests
{
    private static readonly DateTime Day1 = new(2026, 12, 22, 21, 0, 0, DateTimeKind.Utc); // 23.12 (TR)
    private static readonly DateTime Day2 = Day1.AddDays(1);
    private static readonly DateTime Day3 = Day1.AddDays(2);

    private static readonly CarrierMovement Accepted = new(Day1, "Kabul Edildi", "ÜMRANİYE");
    private static readonly CarrierMovement Bagged = new(Day1, "Torbaya Eklendi", "ÜMRANİYE");
    private static readonly CarrierMovement Sent = new(Day1, "Gönderildi", "ÜMRANİYE");
    private static readonly CarrierMovement Arrived = new(Day2, "Kabul Edildi", "KADIKÖY");
    private static readonly CarrierMovement OutForDelivery = new(Day3, "Dağıtıma Çıkarıldı", "KADIKÖY");

    // Geçmişe yazılan zaman: hareketin günü + sorgu saati.
    private static (string, DateTime) Rec(CarrierMovement m) =>
        ($"{m.Description} ({m.Location})", m.At!.Value.AddHours(9));

    private static IReadOnlyList<CarrierMovement> Select(IReadOnlyList<CarrierMovement> all, DateTime? lastAt,
        params CarrierMovement[] recorded) =>
        CarrierShippingService.NewMovements(all, lastAt, recorded.Select(Rec).ToList());

    [Fact]
    public void First_query_takes_every_movement()
    {
        Assert.Equal([Accepted, Bagged], Select([Accepted, Bagged], null));
    }

    [Fact]
    public void Later_movements_of_the_same_day_are_not_skipped()
    {
        // Sabah yalnızca "Kabul Edildi" vardı; akşam sorgusunda aynı güne ait iki hareket daha geldi.
        Assert.Equal([Bagged, Sent], Select([Accepted, Bagged, Sent], Day1, Accepted));
        Assert.Equal([Sent, Arrived], Select([Accepted, Bagged, Sent, Arrived], Day1, Accepted, Bagged));
    }

    [Fact]
    public void Nothing_new_when_every_movement_is_already_recorded()
    {
        Assert.Empty(Select([Accepted, Bagged], Day1, Accepted, Bagged));
    }

    [Fact]
    public void New_day_is_found_even_when_the_last_recorded_movement_was_the_oldest()
    {
        // Önceki sürüm PTT listesini ters sırayla kaydettiyse "son hareket" en eski hareket olarak kalmıştı;
        // yeni gün yine bulunur, zaten yazılmış olanlar tekrar yazılmaz.
        Assert.Equal([OutForDelivery], Select([Accepted, Bagged, Arrived, OutForDelivery], Day1, Arrived, Bagged, Accepted));
    }

    [Fact]
    public void Movements_older_than_the_last_recorded_day_are_not_added()
    {
        // Son hareket elle girilmişse (PTT listesinde yok) yalnızca o gün ve sonrası alınır.
        Assert.Equal([Arrived], Select([Accepted, Bagged, Arrived], Day2));
        Assert.Empty(Select([Accepted, Bagged], Day2));
    }
}
