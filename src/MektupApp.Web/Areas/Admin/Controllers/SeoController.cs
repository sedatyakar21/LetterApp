using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Seo;
using MektupApp.Domain.Common;
using MektupApp.Domain.Seo;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class SeoPageForm
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;

    [StringLength(SeoSettings.TitleMax)]
    public string? Title { get; set; }

    [StringLength(SeoSettings.DescriptionMax)]
    public string? Description { get; set; }
}

public sealed class SeoForm
{
    [Required(ErrorMessage = "Site adı zorunludur."), StringLength(60), Display(Name = "Site adı")]
    public string SiteName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Varsayılan açıklama zorunludur."), StringLength(SeoSettings.DescriptionMax)]
    [Display(Name = "Varsayılan açıklama (meta description)")]
    public string DefaultDescription { get; set; } = string.Empty;

    [StringLength(SeoSettings.KeywordsMax), Display(Name = "Anahtar kelimeler")]
    public string? Keywords { get; set; }

    [Display(Name = "Arama motorları siteyi indekslesin")]
    public bool AllowIndexing { get; set; } = true;

    [StringLength(SeoSettings.VerificationMax + 100), Display(Name = "Google Search Console")]
    public string? GoogleVerification { get; set; }

    [StringLength(SeoSettings.VerificationMax + 100), Display(Name = "Bing Webmaster Tools")]
    public string? BingVerification { get; set; }

    [StringLength(SeoSettings.VerificationMax + 100), Display(Name = "Yandex Webmaster")]
    public string? YandexVerification { get; set; }

    [StringLength(SeoSettings.UrlMax), Display(Name = "Instagram")] public string? Instagram { get; set; }
    [StringLength(SeoSettings.UrlMax), Display(Name = "Facebook")] public string? Facebook { get; set; }
    [StringLength(SeoSettings.UrlMax), Display(Name = "X (Twitter)")] public string? X { get; set; }
    [StringLength(SeoSettings.UrlMax), Display(Name = "YouTube")] public string? YouTube { get; set; }
    [StringLength(SeoSettings.UrlMax), Display(Name = "TikTok")] public string? TikTok { get; set; }
    [StringLength(SeoSettings.UrlMax), Display(Name = "LinkedIn")] public string? LinkedIn { get; set; }

    [StringLength(SeoSettings.UrlMax), Display(Name = "App Store (iPhone)")] public string? AppStoreUrl { get; set; }
    [StringLength(SeoSettings.UrlMax), Display(Name = "Google Play (Android)")] public string? PlayStoreUrl { get; set; }

    public List<SeoPageForm> Pages { get; set; } = [];

    // Sadece görüntüleme
    public bool HasShareImage { get; set; }
    public bool ShowPayTrLogo { get; set; } = true;
    public bool ShowIyzicoLogo { get; set; } = true;
    public bool ShowSameDayNote { get; set; } = true;
    public string SameDayNote { get; set; } = SeoSettings.DefaultSameDayNote;
    public TimeOnly PostingCutoff { get; set; } = MektupApp.Domain.Letters.PostingSchedule.DefaultCutoff;
    public AppUpdateInfo AppUpdate { get; set; } = new(null, null, null, null, SeoSettings.DefaultAppUpdateMessage);
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public static SeoForm From(SeoSnapshot s) => new()
    {
        SiteName = s.SiteName,DefaultDescription = s.DefaultDescription, Keywords = s.Keywords,
        AllowIndexing = s.AllowIndexing, GoogleVerification = s.GoogleVerification, BingVerification = s.BingVerification,
        YandexVerification = s.YandexVerification,
        Instagram = s.Social.Instagram, Facebook = s.Social.Facebook, X = s.Social.X,
        YouTube = s.Social.YouTube, TikTok = s.Social.TikTok, LinkedIn = s.Social.LinkedIn,
        AppStoreUrl = s.AppStoreUrl, PlayStoreUrl = s.PlayStoreUrl,
        Pages = SeoSettings.Pages.Select(p =>
        {
            var o = s.PageFor(p.Key);
            return new SeoPageForm { Key = p.Key, Label = p.Label, Path = p.Path, Title = o.Title, Description = o.Description };
        }).ToList(),
        HasShareImage = s.HasShareImage,
        ShowPayTrLogo = s.ShowPayTrLogo,
        ShowIyzicoLogo = s.ShowIyzicoLogo,
        ShowSameDayNote = s.ShowSameDayNote,
        SameDayNote = s.SameDayNoteEdit,
        PostingCutoff = s.Cutoff,
        AppUpdate = s.AppUpdateOrDefault,
        UpdatedAt = s.UpdatedBy == "sistem" ? null : s.UpdatedAt,
        UpdatedBy = s.UpdatedBy
    };

    public UpdateSeoCommand ToCommand() => new(
        SiteName, DefaultDescription, Keywords, GoogleVerification, BingVerification, YandexVerification, AllowIndexing,
        new SocialLinks { Instagram = Instagram, Facebook = Facebook, X = X, YouTube = YouTube, TikTok = TikTok, LinkedIn = LinkedIn },
        Pages.Select(p => (p.Key, p.Title, p.Description)).ToList(),
        AppStoreUrl, PlayStoreUrl);
}

/// <summary>Arama motoru ve sosyal paylaşım ayarları (başlık, açıklama, doğrulama kodları, site haritası).</summary>
public class SeoController(SeoService seo) : AdminControllerBase
{
    private string By => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "yönetici";

    public async Task<IActionResult> Index(CancellationToken ct) => View(SeoForm.From(await seo.GetAsync(ct)));

    [HttpPost]
    public async Task<IActionResult> Index(SeoForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await seo.UpdateAsync(form.ToCommand(), By, ct);
                TempData["Success"] = "SEO ayarları kaydedildi.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex) when (ex is DomainException or AppException)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        // Sayfa adları formdan gelmez; tanımlı listeden tamamlanır.
        var current = await seo.GetAsync(ct);
        form.HasShareImage = current.HasShareImage;
        form.ShowPayTrLogo = current.ShowPayTrLogo;
        form.ShowIyzicoLogo = current.ShowIyzicoLogo;
        form.ShowSameDayNote = current.ShowSameDayNote;
        form.SameDayNote = current.SameDayNoteEdit;
        form.PostingCutoff = current.Cutoff;
        form.AppUpdate = current.AppUpdateOrDefault;
        form.UpdatedAt = SeoForm.From(current).UpdatedAt;
        form.UpdatedBy = current.UpdatedBy;
        foreach (var p in form.Pages)
            if (SeoSettings.Pages.FirstOrDefault(x => x.Key == p.Key) is { } def) { p.Label = def.Label; p.Path = def.Path; }
        return View(form);
    }

    /// <summary>Footer ve ödeme sayfalarındaki PayTR / iyzico logoları.</summary>
    [HttpPost]
    public async Task<IActionResult> PaymentLogos(bool showPayTr, bool showIyzico, CancellationToken ct)
    {
        await seo.SetPaymentLogosAsync(showPayTr, showIyzico, By, ct);
        TempData["Success"] = $"Ödeme logoları kaydedildi: PayTR {(showPayTr ? "görünür" : "gizli")}, iyzico {(showIyzico ? "görünür" : "gizli")}.";
        return Redirect(Url.Action(nameof(Index))! + "#payment-logos");
    }

    /// <summary>Ana sayfa, Mektup Yaz ve mobil ana sayfadaki "aynı gün postaya teslim" notu.</summary>
    [HttpPost]
    public async Task<IActionResult> SameDayNote(bool show, string? text, string? cutoff, CancellationToken ct)
    {
        try
        {
            // <input type="time"> "HH:mm" gönderir.
            if (!TimeOnly.TryParseExact(cutoff, ["HH:mm", "HH:mm:ss"], System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var time))
                throw new DomainException("Son ödeme saatini SS:DD biçiminde girin (ör. 16:00).");
            await seo.SetSameDayNoteAsync(show, text, time, By, ct);
            TempData["Success"] = show ? "Aynı gün teslim notu kaydedildi." : "Aynı gün teslim notu gizlendi.";
        }
        catch (DomainException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return Redirect(Url.Action(nameof(Index))! + "#same-day-note");
    }

    /// <summary>Mobil uygulamanın açılışta gösterdiği güncelleme uyarısı (isteğe bağlı / zorunlu).</summary>
    [HttpPost]
    public async Task<IActionResult> AppUpdate(string? androidLatest, string? androidMin, string? iosLatest, string? iosMin,
        string? message, CancellationToken ct)
    {
        try
        {
            await seo.SetAppUpdateAsync(androidLatest, androidMin, iosLatest, iosMin, message, By, ct);
            TempData["Success"] = "Uygulama güncelleme uyarısı kaydedildi.";
        }
        catch (DomainException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return Redirect(Url.Action(nameof(Index))! + "#app-update");
    }

    [HttpPost]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> ShareImage(IFormFile? image, CancellationToken ct)
    {
        try
        {
            if (image is null) throw new AppException("Lütfen bir görsel seçin.");
            await using var stream = image.OpenReadStream();
            await seo.SetShareImageAsync(stream, image.FileName, image.Length, By, ct);
            TempData["Success"] = "Paylaşım görseli güncellendi.";
        }
        catch (AppException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> RemoveShareImage(CancellationToken ct)
    {
        await seo.RemoveShareImageAsync(By, ct);
        TempData["Success"] = "Paylaşım görseli kaldırıldı.";
        return RedirectToAction(nameof(Index));
    }
}
