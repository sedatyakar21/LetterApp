using MektupApp.Domain.Common;
using MektupApp.Domain.Seo;

namespace MektupApp.Domain.Tests;

public class AppUpdateTests
{
    [Theory]
    [InlineData("1.1.1", "1.1.2", -1)]
    [InlineData("1.2", "1.2.0", 0)]
    [InlineData("1.10.0", "1.9.9", 1)]
    [InlineData("2", "1.99.99", 1)]
    public void Versions_are_compared_numerically(string a, string b, int sign) =>
        Assert.Equal(sign, Math.Sign(AppVersion.Compare(a, b)));

    [Theory]
    [InlineData(" 1.1.2 ", "1.1.2")]
    [InlineData("v1.1.2", "1.1.2")]
    [InlineData("1.1.2+6", "1.1.2")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Version_is_normalized(string? input, string? expected) =>
        Assert.Equal(expected, AppVersion.Normalize(input, "Sürüm"));

    [Theory]
    [InlineData("1..2")]
    [InlineData("1.a")]
    [InlineData("1.2.3.4.5")]
    [InlineData("-1")]
    public void Invalid_version_is_rejected(string input) =>
        Assert.Throws<DomainException>(() => AppVersion.Normalize(input, "Sürüm"));

    [Fact]
    public void Update_settings_are_saved_and_default_message_is_not_stored()
    {
        var s = SeoSettings.CreateDefault();
        Assert.Null(s.AndroidLatestVersion);
        Assert.Equal(SeoSettings.DefaultAppUpdateMessage, s.AppUpdateMessageText);

        s.SetAppUpdate("1.1.2", "1.1.0", "1.1.2", null, SeoSettings.DefaultAppUpdateMessage, "admin@test");
        Assert.Equal("1.1.2", s.AndroidLatestVersion);
        Assert.Equal("1.1.0", s.AndroidMinVersion);
        Assert.Equal("1.1.2", s.IosLatestVersion);
        Assert.Null(s.IosMinVersion);
        Assert.Null(s.AppUpdateMessage);

        s.SetAppUpdate(null, null, null, null, "Yeni sürüm!", "admin@test");
        Assert.Null(s.AndroidLatestVersion);
        Assert.Equal("Yeni sürüm!", s.AppUpdateMessageText);
    }

    [Fact]
    public void Min_version_cannot_exceed_latest() =>
        Assert.Throws<DomainException>(() =>
            SeoSettings.CreateDefault().SetAppUpdate("1.1.0", "1.2.0", null, null, null, "admin@test"));
}
