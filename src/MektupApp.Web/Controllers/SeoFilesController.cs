using System.Text;
using System.Xml;
using MektupApp.Application.Blog;
using MektupApp.Application.Campaigns;
using MektupApp.Application.Legal;
using MektupApp.Application.Notifications;
using MektupApp.Application.Seo;
using MektupApp.Domain.Seo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace MektupApp.Web.Controllers;

/// <summary>Arama motorları için otomatik üretilen dosyalar: sitemap.xml, robots.txt ve varsayılan paylaşım görseli.</summary>
public class SeoFilesController(SeoService seo, NotificationOptions site) : Controller
{
    /// <summary>Taranmaması gereken (üyeye özel / yönetim / teknik) adresler.</summary>
    private static readonly string[] Disallowed =
    [
        "/yonetim", "/api/", "/hesabim", "/mektuplarim", "/mektup/", "/mektup-yaz", "/puanlarim",
        "/odeme/", "/sifremi-unuttum", "/sifre-sifirla", "/kayit/onay/", "/giris/google", "/kayit/google", "/Account/"
    ];

    private string Site => site.SiteUrl.TrimEnd('/');

    [HttpGet("robots.txt")]
    [ResponseCache(Duration = 3600)]
    public async Task<IActionResult> Robots(CancellationToken ct)
    {
        var s = await seo.GetAsync(ct);
        var sb = new StringBuilder("User-agent: *\n");
        if (!s.AllowIndexing)
            sb.Append("Disallow: /\n");
        else
        {
            foreach (var path in Disallowed) sb.Append("Disallow: ").Append(path).Append('\n');
            sb.Append("Allow: /\n\nSitemap: ").Append(Site).Append("/sitemap.xml\n");
        }
        return Content(sb.ToString(), "text/plain; charset=utf-8");
    }

    [HttpGet("sitemap.xml")]
    [ResponseCache(Duration = 3600)]
    public async Task<IActionResult> Sitemap(
        [FromServices] BlogService blog, [FromServices] CampaignService campaigns, [FromServices] LegalDocumentService legal,
        CancellationToken ct)
    {
        var s = await seo.GetAsync(ct);
        var urls = new List<(string Loc, DateTime? LastMod)>();
        if (s.AllowIndexing)
        {
            urls.AddRange(SeoSettings.Pages.Where(p => p.InSitemap).Select(p => (p.Path, (DateTime?)null)));
            urls.AddRange((await blog.ListPublishedAsync(1, 5000, ct)).Items
                .Select(p => (Url.Action("Post", "Blog", new { slug = p.Slug })!, (DateTime?)p.UpdatedAt)));
            urls.AddRange((await campaigns.ListCurrentAsync(ct))
                .Select(c => (Url.Action("Detail", "Campaigns", new { slug = c.Slug })!, (DateTime?)null)));
            urls.AddRange((await legal.ListPublishedAsync(footerOnly: false, ct))
                .Select(d => (Url.Action("Show", "Legal", new { slug = d.Slug })!, (DateTime?)d.UpdatedAt)));
        }

        var ms = new MemoryStream();
        await using (var w = XmlWriter.Create(ms, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, Async = true }))
        {
            await w.WriteStartDocumentAsync();
            w.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");
            foreach (var (loc, lastMod) in urls.DistinctBy(u => u.Loc))
            {
                w.WriteStartElement("url");
                w.WriteElementString("loc", Site + loc);
                if (lastMod is { } m) w.WriteElementString("lastmod", m.ToString("yyyy-MM-dd"));
                w.WriteEndElement();
            }
            w.WriteEndElement();
            await w.WriteEndDocumentAsync();
        }
        return File(ms.ToArray(), "application/xml; charset=utf-8");
    }

    [HttpGet("seo/paylasim-gorseli")]
    [ResponseCache(Duration = 3600)]
    public async Task<IActionResult> ShareImage(CancellationToken ct)
    {
        var file = await seo.OpenShareImageAsync(ct);
        if (file is null) return NotFound();
        new FileExtensionContentTypeProvider().TryGetContentType(file.Value.Key, out var contentType);
        return File(file.Value.Stream, contentType ?? "application/octet-stream");
    }
}
