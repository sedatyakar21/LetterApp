using MektupApp.Domain.Common;

namespace MektupApp.Domain.Tests;

public class TurkeyTimeTests
{
    [Theory]
    [InlineData(1)] // kış
    [InlineData(7)] // yaz: yaz saati uygulaması yok
    public void Turkey_is_always_three_hours_ahead_of_utc(int month)
    {
        var utc = new DateTime(2026, month, 10, 22, 30, 0, DateTimeKind.Utc);
        var local = TurkeyTime.FromUtc(utc);
        Assert.Equal(new DateTime(2026, month, 11, 1, 30, 0), local);
        Assert.Equal(utc, TurkeyTime.ToUtc(local));
        // Veritabanından okunan zamanın türü belirtilmemiştir; yine UTC sayılır.
        Assert.Equal(local, DateTime.SpecifyKind(utc, DateTimeKind.Unspecified).ToTurkeyTime());
    }
}
