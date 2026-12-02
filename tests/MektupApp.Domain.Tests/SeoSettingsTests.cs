using MektupApp.Domain.Blog;
using MektupApp.Domain.Common;
using MektupApp.Domain.Seo;

namespace MektupApp.Domain.Tests;

public class SeoSettingsTests
{
    private static void Update(SeoSettings s, string? google = null, string? instagram = null, bool allowIndexing = true) =>
        s.Update("BiMektubum", "Varsayılan açıklama", null, google, null, null, allowIndexing,
            new SocialLinks { Instagram = instagram }, "admin@test");

    [Fact]
    public void Default_allows_indexing_and_has_description()
    {
        var s = SeoSettings.CreateDefault();
        Assert.True(s.AllowIndexing);
        Assert.False(string.IsNullOrWhiteSpace(s.DefaultDescription));
        Assert.Equal(SeoSettings.SingletonId, s.Id);
    }

    [Fact]
    public void Verification_code_is_extracted_from_pasted_meta_tag()
    {
        var s = SeoSettings.CreateDefault();
        Update(s, google: "<meta name=\"google-site-verification\" content=\"abc123_XYZ-9\" />");
        Assert.Equal("abc123_XYZ-9", s.GoogleVerification);
    }

    [Theory]
    [InlineData("abc def")]
    [InlineData("abc\"><script>")]
    public void Invalid_verification_code_is_rejected(string code)
    {
        var s = SeoSettings.CreateDefault();
        Assert.Throws<DomainException>(() => Update(s, google: code));
    }

    [Theory]
    [InlineData("http://instagram.com/bimektubum")]
    [InlineData("javascript:alert(1)")]
    [InlineData("instagram.com/bimektubum")]
    public void Social_links_must_be_https(string url)
    {
        var s = SeoSettings.CreateDefault();
        Assert.Throws<DomainException>(() => Update(s, instagram: url));
    }

    [Fact]
    public void Social_links_are_listed_for_structured_data()
    {
        var s = SeoSettings.CreateDefault();
        Update(s, instagram: "https://instagram.com/bimektubum");
        Assert.Equal(["https://instagram.com/bimektubum"], s.Social.All());
    }

    [Fact]
    public void Empty_page_overrides_are_dropped_and_unknown_pages_rejected()
    {
        var s = SeoSettings.CreateDefault();
        s.SetPages([new SeoPageOverride("Home/Faq", "SSS", null), new SeoPageOverride("Blog/Index", " ", "")], "admin@test");
        Assert.Single(s.PageOverrides);
        Assert.Equal("SSS", s.PageFor("Home/Faq")!.Title);
        Assert.Null(s.PageFor("Blog/Index"));

        Assert.Throws<DomainException>(() => s.SetPages([new SeoPageOverride("Admin/Index", "x", null)], "admin@test"));
    }

    [Fact]
    public void Page_title_longer_than_limit_is_rejected()
    {
        Assert.Throws<DomainException>(() => new SeoPageOverride("Home/Faq", new string('a', SeoSettings.TitleMax + 1), null));
    }

    [Fact]
    public void Share_image_change_returns_old_key()
    {
        var s = SeoSettings.CreateDefault();
        Assert.Null(s.SetShareImage("a.png", "admin@test"));
        Assert.Equal("a.png", s.SetShareImage("b.png", "admin@test"));
        Assert.Equal("b.png", s.SetShareImage(null, "admin@test"));
        Assert.Null(s.ShareImageKey);
    }

    [Fact]
    public void App_links_are_optional_and_apple_id_is_extracted()
    {
        var s = SeoSettings.CreateDefault();
        s.SetAppLinks(null, " ", "admin@test");
        Assert.Null(s.AppStoreUrl);
        Assert.Null(s.PlayStoreUrl);

        s.SetAppLinks("https://apps.apple.com/tr/app/bimektubum/id1234567890",
            "https://play.google.com/store/apps/details?id=com.bimektubum.bimektubum", "admin@test");
        Assert.Equal("1234567890", SeoSettings.AppleAppId(s.AppStoreUrl));
        Assert.StartsWith("https://play.google.com/", s.PlayStoreUrl);
    }

    [Theory]
    [InlineData("https://example.com/app", null)]
    [InlineData(null, "https://apps.apple.com/tr/app/x/id123456")]
    [InlineData("http://apps.apple.com/tr/app/x/id123456", null)]
    public void App_links_must_point_to_their_store(string? appStore, string? play)
    {
        var s = SeoSettings.CreateDefault();
        Assert.Throws<DomainException>(() => s.SetAppLinks(appStore, play, "admin@test"));
    }

    [Fact]
    public void Blog_post_seo_fields_are_optional()
    {
        var post = BlogPost.CreateDraft("Başlık", "Özet", "İçerik", "Yazar");
        post.SetSeo("  ", null);
        Assert.Null(post.SeoTitle);
        post.SetSeo("Arama başlığı", "Arama açıklaması");
        Assert.Equal("Arama başlığı", post.SeoTitle);
        Assert.Equal("Arama açıklaması", post.SeoDescription);
    }
}
