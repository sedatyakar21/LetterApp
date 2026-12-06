using MektupApp.Domain.Common;
using MektupApp.Domain.Counters;

namespace MektupApp.Domain.Tests;

public class LoveCounterTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Date = new(2025, 3, 1, 21, 0, 0, DateTimeKind.Utc);

    private static LoveCounter Counter() =>
        LoveCounter.Create(Guid.NewGuid(), Date, CounterMode.Since, " Sensiz ", "Geçti", "❤️", "😔", Now);

    [Fact]
    public void Texts_are_trimmed_and_empty_ones_become_null()
    {
        var c = Counter();
        Assert.Equal("Sensiz", c.TopText);
        c.Update(Date, CounterMode.Until, "Kavuşmamıza", "  ", "", "⏳", Now);
        Assert.Equal(CounterMode.Until, c.Mode);
        Assert.Null(c.BottomText);
        Assert.Null(c.TopEmoji);
    }

    [Fact]
    public void Counter_needs_at_least_one_text_or_emoji() =>
        Assert.Throws<DomainException>(() => LoveCounter.Create(Guid.NewGuid(), Date, CounterMode.Since, " ", null, "", null, Now));

    [Fact]
    public void Text_longer_than_limit_is_rejected() =>
        Assert.Throws<DomainException>(() => Counter().Update(Date, CounterMode.Since, new string('a', LoveCounter.TextMax + 1), null, null, null, Now));

    [Fact]
    public void Date_outside_range_is_rejected()
    {
        Assert.Throws<DomainException>(() => Counter().Update(new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc), CounterMode.Since, "A", null, null, null, Now));
        Assert.Throws<DomainException>(() => Counter().Update(new DateTime(2200, 1, 1, 0, 0, 0, DateTimeKind.Utc), CounterMode.Until, "A", null, null, null, Now));
    }

    [Fact]
    public void Unknown_mode_is_rejected() =>
        Assert.Throws<DomainException>(() => Counter().Update(Date, (CounterMode)7, "A", null, null, null, Now));

    [Fact]
    public void Changing_image_returns_old_key_for_deletion()
    {
        var c = Counter();
        Assert.Null(c.SetImage("a.jpg", Now));
        Assert.Equal("a.jpg", c.SetImage("b.jpg", Now));
        Assert.Null(c.SetImage("b.jpg", Now)); // aynı fotoğraf: silinecek bir şey yok
        Assert.Equal("b.jpg", c.SetImage(null, Now));
        Assert.Null(c.ImageKey);
    }
}
