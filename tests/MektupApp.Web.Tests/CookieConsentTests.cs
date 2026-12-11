using MektupApp.Web.Infrastructure;

namespace MektupApp.Web.Tests;

public class CookieConsentTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("functional")]
    [InlineData("0:functional")] // eski sürüm: yeniden sorulur
    [InlineData("1:functional")] // harici içerik kategorisinden önceki sürüm
    [InlineData("x:functional")]
    public void Missing_or_outdated_choice_means_not_asked_yet(string? value) => Assert.Null(CookieConsent.Parse(value));

    [Fact]
    public void Rejecting_is_a_valid_choice_without_optional_cookies()
    {
        var c = CookieConsent.Parse($"{CookieConsent.Version}:");
        Assert.NotNull(c);
        Assert.False(c.Allows(CookieConsent.Functional));
    }

    [Fact]
    public void Only_known_optional_categories_are_accepted()
    {
        var c = CookieConsent.Parse($"{CookieConsent.Version}:functional,marketing,necessary");
        Assert.NotNull(c);
        Assert.True(c.Allows(CookieConsent.Functional));
        Assert.False(c.Allows("marketing"));
        Assert.False(c.Allows(CookieConsent.External));
    }

    /// <summary>
    /// "Tümünü kabul et" iki kategoriyi birden yazar. Ayırıcı virgül olursa ASP.NET Core çerezi hiç okumaz ve bildirim
    /// her sayfada yeniden çıkar; tarayıcının yazdığı biçim sunucunun gerçek çerez ayrıştırıcısından geçmelidir.
    /// </summary>
    [Fact]
    public void Accept_all_value_survives_the_request_cookie_parser()
    {
        var ctx = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        ctx.Request.Headers.Cookie = $"{CookieConsent.CookieName}={CookieConsent.Version}:functional.external; diger=1";
        var c = CookieConsent.From(ctx.Request);
        Assert.NotNull(c);
        Assert.True(c.Allows(CookieConsent.Functional));
        Assert.True(c.Allows(CookieConsent.External));
    }

    [Fact]
    public void External_content_is_a_separate_optional_choice()
    {
        var c = CookieConsent.Parse($"{CookieConsent.Version}:external");
        Assert.NotNull(c);
        Assert.True(c.Allows(CookieConsent.External));
        Assert.False(c.Allows(CookieConsent.Functional));
        Assert.False(CookieConsent.Categories.Single(x => x.Key == CookieConsent.External).Required);
    }
}
