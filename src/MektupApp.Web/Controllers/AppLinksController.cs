using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MektupApp.Web.Controllers;

/// <summary>
/// Telefonda site bağlantılarının (ör. bildirimlerdeki /mektup/{no}/yorum) uygulama kuruluysa uygulamada açılması için
/// Android ve Apple'ın okuduğu doğrulama dosyaları. Uygulama kurulu değilse bağlantı sitede açılır.
/// </summary>
public class AppLinksController(IOptions<AppLinksOptions> options) : Controller
{
    /// <summary>Android App Links: uygulamanın imza parmak izi bu alan adı için doğrulanır.</summary>
    [HttpGet("/.well-known/assetlinks.json")]
    [ResponseCache(Duration = 3600)]
    public IActionResult AssetLinks()
    {
        var o = options.Value;
        var fingerprints = o.ValidFingerprints;
        if (fingerprints.Count == 0) return NotFound();
        return Json(new[]
        {
            new
            {
                relation = new[] { "delegate_permission/common.handle_all_urls" },
                target = new { @namespace = "android_app", package_name = o.AndroidPackageName, sha256_cert_fingerprints = fingerprints }
            }
        });
    }

    /// <summary>iOS Universal Links: yalnızca <see cref="AppLinksOptions.Paths"/> uygulamada açılır.</summary>
    [HttpGet("/.well-known/apple-app-site-association")]
    [ResponseCache(Duration = 3600)]
    public IActionResult AppleAppSiteAssociation()
    {
        var appId = options.Value.IosAppId;
        if (appId is null) return NotFound();
        return Json(new
        {
            applinks = new
            {
                details = new[]
                {
                    new { appIDs = new[] { appId }, components = AppLinksOptions.Paths.Select(p => new Dictionary<string, string> { ["/"] = p }).ToArray() }
                }
            }
        });
    }
}
