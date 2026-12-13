using MektupApp.Application.Letters;
using MektupApp.Domain.Letters;
using MektupApp.Web.Infrastructure;
using Xunit;

namespace MektupApp.Web.Tests;

public class EnvelopeInkTests
{
    private static LetterColorDto Envelope(string hex) =>
        new(Guid.NewGuid(), LetterColorKind.Envelope, "X", "X", hex, 1, false, false);

    [Theory]
    [InlineData("#ffffff", "")]          // Beyaz: logo renkleri
    [InlineData("#f4b6c6", "")]          // Pembe
    [InlineData("#d2b48c", "")]          // Kraft
    [InlineData("#b8323f", "env-ink-dark")] // Kırmızı: siyah
    [InlineData("#1f2f55", "env-ink-dark")] // Lacivert: siyah
    public void Ink_follows_envelope_color(string hex, string expected) =>
        Assert.Equal(expected, LetterColorStyles.EnvelopeInkClass(Envelope(hex)));
}
