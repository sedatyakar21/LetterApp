using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class LetterRichTextTests
{
    [Fact]
    public void Keeps_allowed_formatting_and_extracts_plain_text()
    {
        var r = LetterRichText.Parse("Merhaba <b>canım</b> <i>annem</i>,\n<u>özledim</u> <span class=\"rt-ink-Navy\">çok</span>");
        Assert.Equal("Merhaba canım annem,\nözledim çok", r.Text);
        Assert.Equal("Merhaba <b>canım</b> <i>annem</i>,\n<u>özledim</u> <span class=\"rt-ink-Navy\">çok</span>", r.Html);
        Assert.True(r.HasFormatting);
    }

    [Fact]
    public void Strips_scripts_links_and_attributes_and_encodes_text()
    {
        var r = LetterRichText.Parse("<script>alert(1)</script><a href=\"javascript:x\" onclick=\"y\">link</a><b onmouseover=\"z\">x &lt;y&gt;</b><img src=x onerror=alert(1)>");
        Assert.Equal("linkx <y>", r.Text);
        Assert.Equal("link<b>x &lt;y&gt;</b>", r.Html);
        Assert.DoesNotContain("script", r.Html);
        Assert.DoesNotContain("on", r.Html.Replace("link", ""));
    }

    [Fact]
    public void Browser_blocks_and_editor_colors_are_normalized()
    {
        var r = LetterRichText.Parse("Satır 1<div>Satır <font color=\"#7a1f33\">2</font></div><div><br></div><div>Satır&nbsp;3</div>");
        Assert.Equal("Satır 1\nSatır 2\n\nSatır 3", r.Text);
        Assert.Contains("<span class=\"rt-ink-Burgundy\">2</span>", r.Html);
    }

    [Fact]
    public void Unknown_colors_are_ignored_and_plain_text_has_no_formatting()
    {
        var r = LetterRichText.Parse("<span style=\"color: red\">kırmızı</span> düz");
        Assert.Equal("kırmızı düz", r.Html);
        Assert.False(r.HasFormatting);
    }

    [Fact]
    public void Plain_write_keeps_formatting_only_when_text_is_unchanged()
    {
        var letter = Letter.CreateDraft(Guid.NewGuid(), "Ali", PostalAddress.Draft("", "", "", null),
            Recipient.Draft("Ayşe", RecipientType.Standard, null, PostalAddress.Draft("", "", "", null)));
        letter.WriteFormattedContent("Selam <b>dünya</b>");
        Assert.Equal("Selam dünya", letter.Content);
        Assert.Equal("Selam <b>dünya</b>", letter.FormattedContent);

        letter.WriteContent("Selam dünya"); // mobil: metin aynı
        Assert.NotNull(letter.FormattedContent);

        letter.WriteContent("Selam dünya!"); // mobil: metin değişti
        Assert.Null(letter.FormattedContent);
        Assert.Equal("Selam dünya!", letter.ContentHtml);
    }
}
