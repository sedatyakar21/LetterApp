using System.Text.Json;
using MektupApp.Web.Controllers;
using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Tests;

public class AppLinksTests
{
    private static AppLinksController Controller(AppLinksOptions o) => new(Microsoft.Extensions.Options.Options.Create(o));

    private static JsonElement Body(IActionResult result) =>
        JsonSerializer.SerializeToElement(Assert.IsType<JsonResult>(result).Value);

    [Fact]
    public void Files_are_not_served_until_configured()
    {
        var c = Controller(new AppLinksOptions { AndroidSha256Fingerprints = [" "], IosTeamId = " " });
        Assert.IsType<NotFoundResult>(c.AssetLinks());
        Assert.IsType<NotFoundResult>(c.AppleAppSiteAssociation());
    }

    [Fact]
    public void Android_asset_links_list_package_and_fingerprints()
    {
        var body = Body(Controller(new AppLinksOptions { AndroidSha256Fingerprints = ["aa:bb:cc", "AA:BB:CC", "11:22"] }).AssetLinks());
        var target = body[0].GetProperty("target");
        Assert.Equal("delegate_permission/common.handle_all_urls", body[0].GetProperty("relation")[0].GetString());
        Assert.Equal(("android_app", "com.bimektubum.bimektubum"),
            (target.GetProperty("namespace").GetString(), target.GetProperty("package_name").GetString()));
        Assert.Equal(["AA:BB:CC", "11:22"], target.GetProperty("sha256_cert_fingerprints").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public void Play_fingerprints_come_built_in()
    {
        var body = Body(Controller(new AppLinksOptions()).AssetLinks());
        Assert.Equal(2, body[0].GetProperty("target").GetProperty("sha256_cert_fingerprints").GetArrayLength());
        var apple = Body(Controller(new AppLinksOptions()).AppleAppSiteAssociation());
        Assert.Equal("VV7246982A.com.bimektubum.bimektubum",
            apple.GetProperty("applinks").GetProperty("details")[0].GetProperty("appIDs")[0].GetString());
    }

    [Fact]
    public void Apple_association_opens_only_letter_paths()
    {
        var body = Body(Controller(new AppLinksOptions { IosTeamId = " ABCDE12345 " }).AppleAppSiteAssociation());
        var detail = body.GetProperty("applinks").GetProperty("details")[0];
        Assert.Equal("ABCDE12345.com.bimektubum.bimektubum", detail.GetProperty("appIDs")[0].GetString());
        Assert.Equal("/mektup/*", detail.GetProperty("components")[0].GetProperty("/").GetString());
    }
}
