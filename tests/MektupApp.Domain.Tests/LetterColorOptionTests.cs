using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class LetterColorOptionTests
{
    [Fact]
    public void Create_generates_code_and_normalizes_hex()
    {
        var c = LetterColorOption.Create(LetterColorKind.Envelope, "  Bordo ", "#7A1F33", 6);
        Assert.Equal("Bordo", c.Name);
        Assert.Equal("#7a1f33", c.Hex);
        Assert.Equal(6, c.SortOrder);
        Assert.StartsWith("c", c.Code);
        Assert.True(c.Code.Length <= LetterColorOption.CodeMax);
        Assert.False(c.IsBase);
    }

    [Theory]
    [InlineData("#abc", "#aabbcc")]
    [InlineData("F4B6C6", "#f4b6c6")]
    public void Hex_accepts_short_and_unprefixed_forms(string input, string expected) =>
        Assert.Equal(expected, LetterColorOption.NormalizeHex(input));

    [Theory]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#gggggg")]
    public void Invalid_hex_is_rejected(string hex) =>
        Assert.Throws<DomainException>(() => LetterColorOption.Create(LetterColorKind.Paper, "Lila", hex));

    [Fact]
    public void Name_is_required() =>
        Assert.Throws<DomainException>(() => LetterColorOption.Create(LetterColorKind.Paper, " ", "#ffffff"));

    [Fact]
    public void Base_color_cannot_be_deleted()
    {
        var white = LetterColorOption.Create(LetterColorKind.Paper, "Beyaz", "#ffffff", code: LetterColorOption.BaseCode);
        Assert.Throws<DomainException>(white.Delete);
        Assert.False(white.IsDeleted);
    }

    [Fact]
    public void Delete_marks_color_deleted()
    {
        var c = LetterColorOption.Create(LetterColorKind.Paper, "Lila", "#e6dcf5");
        c.Delete();
        Assert.True(c.IsDeleted);
    }

    [Theory]
    [InlineData("#1f2f55", true)]
    [InlineData("#b8323f", true)]
    [InlineData("#d2b48c", false)]
    [InlineData("#ffffff", false)]
    public void Dark_colors_are_detected(string hex, bool dark) => Assert.Equal(dark, LetterColorOption.IsDark(hex));

    [Fact]
    public void Style_defaults_to_base_color_and_prices_custom_codes_as_colored()
    {
        var style = new LetterStyle("", null, LetterFont.Serif, InkColor.Black);
        Assert.Equal(LetterColorOption.BaseCode, style.Paper);
        Assert.False(style.HasColoredPaper);
        Assert.False(style.HasColoredEnvelope);
        Assert.True((style with { Envelope = "c0123456789ab" }).HasColoredEnvelope);
    }
}
