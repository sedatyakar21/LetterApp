using MektupApp.Application.Seo;
using MektupApp.Domain.Seo;
using MektupApp.Web.Infrastructure;

namespace MektupApp.Web.Tests;

/// <summary>/uygulama (QR kod): telefon kendi mağazasına yönlendirilir.</summary>
public class AppStoreLinkTests
{
    private const string Ios = "https://apps.apple.com/tr/app/bimektubum/id1";
    private const string Play = "https://play.google.com/store/apps/details?id=x";
    private const string IPhone = "Mozilla/5.0 (iPhone; CPU iPhone OS 27_0 like Mac OS X) AppleWebKit/605.1.15 Safari/604.1";
    private const string Android = "Mozilla/5.0 (Linux; Android 16; Pixel 9) AppleWebKit/537.36 Chrome/140.0 Mobile Safari/537.36";
    private const string Desktop = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/140.0 Safari/537.36";

    private static readonly SeoSnapshot Seo = SeoSnapshot.From(SeoSettings.CreateDefault());

    [Theory]
    [InlineData(IPhone, Ios)]
    [InlineData(Android, Play)]
    [InlineData(Desktop, null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Cihaz_kendi_magazasina_gider(string? userAgent, string? expected) =>
        Assert.Equal(expected, AppStoreLink.For(userAgent, Seo with { AppStoreUrl = Ios, PlayStoreUrl = Play }));

    [Fact]
    public void Magaza_baglantisi_yoksa_yonlendirme_yok()
    {
        Assert.Null(AppStoreLink.For(Android, Seo with { AppStoreUrl = Ios, PlayStoreUrl = null }));
        Assert.Null(AppStoreLink.For(IPhone, Seo with { AppStoreUrl = null, PlayStoreUrl = Play }));
    }
}
