using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

/// <summary>Sayfa sayısı, Yönetim → Yazdır'daki A4 baskı yerleşimine göre hesaplanır.</summary>
public class LetterPagesTests
{
    private static string Lines(int n, string line = "a") => string.Join('\n', Enumerable.Repeat(line, n));

    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("Merhaba", 1)]
    public void Short_or_empty_letter_is_one_page(string? content, int pages) =>
        Assert.Equal(pages, LetterPages.Count(content, LetterFont.Serif, TextSize.Medium));

    [Theory]
    [InlineData(25, 1)]
    [InlineData(26, 2)]
    [InlineData(55, 2)]
    [InlineData(56, 3)]
    [InlineData(85, 3)]
    [InlineData(86, 4)]
    public void First_page_holds_25_lines_and_others_30(int lines, int pages) =>
        Assert.Equal(pages, LetterPages.Count(Lines(lines), LetterFont.Serif, TextSize.Medium));

    [Fact]
    public void Long_paragraph_wraps_by_font_and_size()
    {
        var text = new string('a', 83 * 25); // Klasik/Orta'da tam 25 satır
        Assert.Equal(25, LetterPages.Lines(text, LetterFont.Serif, TextSize.Medium));
        Assert.Equal(1, LetterPages.Count(text, LetterFont.Serif, TextSize.Medium));
        Assert.Equal(2, LetterPages.Count(text, LetterFont.Serif, TextSize.Large));  // 69/satır → 31 satır
        Assert.Equal(1, LetterPages.Count(text, LetterFont.Sans, TextSize.Small));   // 109/satır → 20 satır
    }

    [Fact]
    public void Empty_lines_count_but_trailing_newlines_do_not()
    {
        Assert.Equal(3, LetterPages.Lines("a\n\nb", LetterFont.Serif, TextSize.Medium));
        Assert.Equal(1, LetterPages.Lines("a\n\n\n", LetterFont.Serif, TextSize.Medium));
        Assert.Equal(2, LetterPages.Lines("a\r\nb", LetterFont.Serif, TextSize.Medium));
    }

    [Fact]
    public void Letter_page_count_uses_its_style()
    {
        var address = new PostalAddress("Gül Sokak 1", "Kadıköy", "İstanbul", null);
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali", address, new Recipient("Veli", RecipientType.Standard, null, address));
        letter.WriteContent(new string('a', 83 * 25));
        Assert.Equal(1, letter.PageCount);
        letter.ChangeStyle(letter.Style with { Size = TextSize.Large });
        Assert.Equal(2, letter.PageCount);
    }

    [Fact]
    public void Table_covers_every_font_and_size()
    {
        var table = LetterPages.CharsPerLineTable();
        foreach (var font in Enum.GetValues<LetterFont>())
            foreach (var size in Enum.GetValues<TextSize>())
                Assert.True(table[font.ToString()][size.ToString()] > 0);
    }
}
