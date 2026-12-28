using MektupApp.Infrastructure.Persistence;
using Xunit;

namespace MektupApp.Infrastructure.Tests;

/// <summary>Yönetim panelindeki müşteri / sipariş aramasının "içinde geçiyor" kalıpları.</summary>
public class AdminSearchPatternTests
{
    [Theory]
    [InlineData("ali", "%ali%")]
    [InlineData("%50_off", @"%\%50\_off%")]
    [InlineData(@"a[b]\c", @"%a\[b]\\c%")]
    public void Like_pattern_wraps_value_and_escapes_wildcards(string value, string expected) =>
        Assert.Equal(expected, AdminQueries.LikePattern(value));

    [Theory]
    [InlineData("05551234567", "5551234567")]
    [InlineData("0555 123", "555123")]
    [InlineData("+90 555 123 45 67", "5551234567")]
    [InlineData("1234", "1234")]
    [InlineData("SY548640", "")]   // harf varsa telefon araması yok
    [InlineData("ali", "")]
    public void Phone_digits_match_stored_format(string value, string expected) =>
        Assert.Equal(expected, AdminQueries.PhoneDigits(value));
}
