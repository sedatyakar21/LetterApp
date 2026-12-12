using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class CalendarTests
{
    private static readonly PostalAddress Address = new("Atatürk Cad. 1", "Kadıköy", "İstanbul", null);

    private static Letter NewLetter() =>
        Letter.CreateDraft(Guid.NewGuid(), "Ali", Address, new Recipient("Veli", RecipientType.Standard, null, Address));

    private static Postcard Card(string title) => new(Guid.NewGuid(), title, "Aşk");

    private static PriceLine? CalendarLine(Letter letter, PriceList prices) =>
        new LetterPricingPolicy().Calculate(letter, PaymentMethod.Card, prices).Lines
            .SingleOrDefault(l => l.Description.StartsWith("Takvim"));

    [Fact]
    public void Calendar_is_off_by_default_and_not_priced()
    {
        var letter = NewLetter();
        Assert.False(letter.WithCalendar);
        Assert.Null(CalendarLine(letter, new PriceList { CalendarEnabled = true, Calendar = 50m }));
    }

    [Fact]
    public void Chosen_calendar_is_priced_when_offered()
    {
        var letter = NewLetter();
        letter.AddCalendar(true);
        var line = CalendarLine(letter, new PriceList { CalendarEnabled = true, Calendar = 50m });
        Assert.Equal("Takvim", line!.Description);
        Assert.Equal(50m, line.Amount.Amount);
    }

    [Fact]
    public void Calendar_is_not_charged_when_disabled()
    {
        var letter = NewLetter();
        letter.AddCalendar(true);
        Assert.Null(CalendarLine(letter, new PriceList { CalendarEnabled = false, Calendar = 50m }));
    }

    [Fact]
    public void Calendar_is_free_with_enough_extras()
    {
        var prices = new PriceList { CalendarEnabled = true, Calendar = 50m, CalendarFreeMinExtras = 2 };
        var letter = NewLetter();
        letter.AddCalendar(true);
        letter.SetPostcards([Card("A")]);
        Assert.Equal(50m, CalendarLine(letter, prices)!.Amount.Amount);

        letter.SetPostcards([Card("A"), Card("B")]);
        var line = CalendarLine(letter, prices)!;
        Assert.Equal("Takvim (hediye)", line.Description);
        Assert.Equal(0m, line.Amount.Amount);
    }

    [Theory]
    [InlineData(0, 0, 0, true)]   // ücret 0: her zaman ücretsiz
    [InlineData(40, 0, 10, false)] // kural kapalı
    [InlineData(40, 3, 2, false)]
    [InlineData(40, 3, 3, true)]
    public void Free_rule(decimal price, int minExtras, int extras, bool free) =>
        Assert.Equal(free, new PriceList { Calendar = price, CalendarFreeMinExtras = minExtras }.CalendarIsFree(extras));

    [Fact]
    public void Enabling_requires_a_preview_image()
    {
        var s = PricingSettings.Create(new PriceList());
        Assert.Throws<DomainException>(() => s.SetCalendar(true, 40m, 0, null, null, "admin"));

        Assert.Null(s.ReplaceCalendarPreview("cal/preview.png"));
        s.SetCalendar(true, 40m, 3, "  Yeni Yıl Takvimi ", "", "admin");
        Assert.True(s.Prices.CalendarEnabled);
        Assert.Equal(40m, s.Prices.Calendar);
        Assert.Equal(3, s.Prices.CalendarFreeMinExtras);
        Assert.Equal("Yeni Yıl Takvimi", s.CalendarTitleText);
        Assert.Null(s.CalendarDescription);
    }

    [Fact]
    public void Calendar_settings_keep_other_prices_and_validate()
    {
        var s = PricingSettings.Create(new PriceList { Scent = 77m });
        s.SetCalendar(false, 10m, 0, null, null, "admin");
        Assert.Equal(77m, s.Prices.Scent);
        Assert.Equal(PricingSettings.DefaultCalendarTitle, s.CalendarTitleText);
        Assert.Throws<DomainException>(() => s.SetCalendar(false, -1m, 0, null, null, "admin"));
        Assert.Throws<DomainException>(() => s.SetCalendar(false, 10m, -1, null, null, "admin"));
    }

    [Fact]
    public void Replacing_print_file_returns_old_key_and_keeps_name()
    {
        var s = PricingSettings.Create(new PriceList());
        Assert.Null(s.ReplaceCalendarPrint("cal/a.pdf", "takvim-2027.pdf"));
        Assert.Equal("takvim-2027.pdf", s.CalendarPrintFileName);
        Assert.Equal("cal/a.pdf", s.ReplaceCalendarPrint("cal/b.pdf", "yeni.pdf"));
    }
}
