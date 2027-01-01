using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Security.Claims;
using MektupApp.Application.Pricing;
using MektupApp.Application.Support;
using MektupApp.Domain.Common;
using MektupApp.Domain.Support;
using MektupApp.Web.Infrastructure;
using MektupApp.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace MektupApp.Web.Controllers;

public class HomeController(PricingService pricing, MektupApp.Application.Blog.BlogService blog,
    MektupApp.Application.Campaigns.CampaignService campaigns, MektupApp.Application.Reviews.ReviewService reviews,
    MektupApp.Application.Counters.CounterService counters) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        // Üyenin özlem sayacı varsa ana sayfadaki görselin yerinde gösterilir (ziyaretçininki tarayıcıdan okunur).
        if (User.ViewerId() is { } viewer && await counters.GetAsync(viewer, ct) is { } counter)
            ViewBag.Counter = new
            {
                date = counter.Date,
                mode = counter.Mode == MektupApp.Domain.Counters.CounterMode.Until ? "until" : "since",
                top = counter.TopText, bottom = counter.BottomText,
                topEmoji = counter.TopEmoji, bottomEmoji = counter.BottomEmoji,
                image = counter.ImageVersion is null ? null : Url.Action("Image", "Counter", new { v = counter.ImageVersion })
            };
        ViewBag.LatestPosts = await blog.LatestAsync(3, ct);
        ViewBag.ActiveCampaigns = (await campaigns.ListActiveAsync(User.ViewerId(), ct)).Take(3).ToList(); // üyeye özel olanlar en önde
        ViewBag.Reviews = (await reviews.ListApprovedAsync(1, 3, ct)).Items;
        ViewBag.ReviewSummary = await reviews.GetSummaryAsync(ct);
        return View(await pricing.GetCurrentAsync(ct));
    }

    [HttpGet("sss")]
    public async Task<IActionResult> Faq(CancellationToken ct) => View(await pricing.GetCurrentAsync(ct));

    [HttpGet("hakkimizda")]
    public IActionResult About() => View();

    [HttpGet("iletisim")]
    public IActionResult Contact([FromServices] SecurityCodeService securityCodes) => View(new ContactForm
    {
        // Giriş yapmış üyede ad ve e-posta hazır gelir (değiştirilebilir).
        Name = User.Identity?.IsAuthenticated == true ? User.Identity.Name ?? "" : "",
        Email = User.FindFirstValue(ClaimTypes.Email) ?? "",
        SecurityToken = securityCodes.CreateToken()
    });

    /// <summary>İletişim formu: mesaj kaydedilir (Yönetim → İletişim Mesajları), destek adresine e-postayla bildirilir.</summary>
    [HttpPost("iletisim"), ValidateAntiForgeryToken, EnableRateLimiting(PasswordResetRateLimit.ContactPolicy)]
    public async Task<IActionResult> Contact(ContactForm form, [FromServices] ContactMessageService messages,
        [FromServices] IOptions<SupportOptions> support, [FromServices] SecurityCodeService securityCodes, CancellationToken ct)
    {
        // Gizli alan doluysa otomatik gönderimdir: kaydedilmez, ama başarılı gibi görünür.
        if (!string.IsNullOrEmpty(form.Website))
        {
            TempData["Success"] = ContactSentMessage;
            return RedirectToAction(nameof(Contact));
        }
        // Güvenlik kodu diğer alanlardan önce denetlenir; hata olursa her durumda yeni kod gösterilir.
        if (ModelState.IsValid && !securityCodes.Verify(form.SecurityToken, form.SecurityCode))
            ModelState.AddModelError(nameof(ContactForm.SecurityCode),
                securityCodes.CodeOf(form.SecurityToken) is null
                    ? "Güvenlik kodunun süresi doldu. Lütfen yeni kodu girin."
                    : "Güvenlik kodu hatalı. Lütfen resimdeki rakamları girin.");
        if (!ModelState.IsValid) return ContactAgain(form, securityCodes);
        try
        {
            await messages.SendAsync(new SendContactMessageCommand(form.Name, form.Email, form.Phone, form.Topic!.Value, form.Message,
                User.ViewerId()), support.Value.Email, ct);
        }
        catch (DomainException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return ContactAgain(form, securityCodes);
        }
        TempData["Success"] = ContactSentMessage;
        return RedirectToAction(nameof(Contact));
    }

    /// <summary>Form hatayla geri döner: girilenler korunur, güvenlik kodu yenilenir (eski kod tekrar kullanılamaz).</summary>
    private ViewResult ContactAgain(ContactForm form, SecurityCodeService securityCodes)
    {
        // Form alanları değeri ModelState'ten okur: anahtar yenilenir, girilen kod silinir (hata mesajı kalır).
        ModelState.Remove(nameof(ContactForm.SecurityToken));
        ModelState.SetModelValue(nameof(ContactForm.SecurityCode), null, "");
        form.SecurityToken = securityCodes.CreateToken();
        form.SecurityCode = null;
        return View(nameof(Contact), form);
    }

    /// <summary>Güvenlik kodu görseli (SVG). Önbelleğe alınmaz.</summary>
    [HttpGet("guvenlik-kodu")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult SecurityCodeImage(string? t, [FromServices] SecurityCodeService securityCodes)
    {
        if (securityCodes.CodeOf(t) is not { } code) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'";
        return Content(SecurityCodeService.RenderSvg(code), "image/svg+xml; charset=utf-8");
    }

    /// <summary>"Yeni kod" düğmesi: yeni anahtar üretir (görsel bu anahtarla /guvenlik-kodu adresinden yüklenir).</summary>
    // Ayrı ve daha geniş sınır: "yeni kod" istemek iletişim formunun 15 dakikada 5 mesaj hakkından düşmez.
    [HttpPost("guvenlik-kodu/yeni"), ValidateAntiForgeryToken, EnableRateLimiting(PasswordResetRateLimit.RegistrationPolicy)]
    public IActionResult NewSecurityCode([FromServices] SecurityCodeService securityCodes) =>
        Json(new { token = securityCodes.CreateToken() });

    private const string ContactSentMessage = "Mesajınız bize ulaştı. En kısa sürede e-posta ya da telefonla size dönüş yapacağız.";

    /// <summary>
    /// Herkese açık hesap silme bilgisi (Google Play "hesap silme bağlantısı" için): adımlar, silinen ve saklanan veriler.
    /// Silme işleminin kendisi giriş gerektirir (hesabim/sil, mobilde Hesabım → Hesabımı sil).
    /// </summary>
    [HttpGet("hesap-silme")]
    public IActionResult AccountDeletion() => View();

    /// <summary>Özlem sayacı: ayarlar ve arka plan fotoğrafı yalnızca ziyaretçinin tarayıcısında saklanır (sunucuya gönderilmez).</summary>
    [HttpGet("sayac")]
    public IActionResult Counter() => View();

    /// <summary>QR kodun adresi: iPhone App Store'a, Android Google Play'e; bağlantı yoksa ve bilgisayarda ana sayfaya.</summary>
    [HttpGet("uygulama")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> App([FromServices] MektupApp.Application.Seo.SeoService seo) =>
        AppStoreLink.For(Request.Headers.UserAgent.ToString(), await seo.GetAsync()) is { } store
            ? Redirect(store)
            : RedirectToAction(nameof(Index));

    /// <summary>
    /// Uygulamayı indir sayfası (Instagram / TikTok profil bağlantısı ve reklamlar için): App Store ve Google Play düğmeleri,
    /// ziyaretçinin telefonuna uyan mağaza önde. utm_source / utm_campaign Google Play'e kaynak olarak taşınır.
    /// </summary>
    [HttpGet("indir")]
    public IActionResult Download() => View(AppStoreLink.PlatformOf(Request.Headers.UserAgent.ToString()));

    /// <summary>Eski adres (kayıt formu, mobil uygulama): yönetim panelinden girilen üyelik sözleşmesine yönlendirir.</summary>
    [HttpGet("uyelik-sozlesmesi")]
    public IActionResult Terms() =>
        RedirectToActionPermanent("Show", "Legal", new { slug = MektupApp.Domain.Legal.LegalDocument.MembershipSlug });

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}

/// <summary>İletişim sayfasındaki form.</summary>
public sealed class ContactForm
{
    [Required(ErrorMessage = "Adınızı ve soyadınızı yazın."), StringLength(ContactMessage.NameMax), Display(Name = "Adınız ve soyadınız")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta adresinizi yazın."), EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi yazın."),
     StringLength(ContactMessage.EmailMax), Display(Name = "E-posta adresiniz")]
    public string Email { get; set; } = string.Empty;

    [StringLength(ContactMessage.PhoneMax), Display(Name = "Telefon numaranız (isteğe bağlı)")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Lütfen bir konu seçin."), Display(Name = "Konu")]
    public ContactTopic? Topic { get; set; }

    [Required(ErrorMessage = "Mesajınızı yazın."), StringLength(ContactMessage.BodyMax, ErrorMessage = "Mesaj en fazla {1} karakter olabilir."),
     Display(Name = "Mesajınız")]
    public string Message { get; set; } = string.Empty;

    /// <summary>Gizli alan (botlar doldurur); insanlar görmez.</summary>
    public string? Website { get; set; }

    /// <summary>Güvenlik kodunun şifreli anahtarı (gizli alan; kodun kendisi bunun içinde).</summary>
    public string? SecurityToken { get; set; }

    [Required(ErrorMessage = "Resimdeki güvenlik kodunu girin."), StringLength(20), Display(Name = "Güvenlik kodu")]
    public string? SecurityCode { get; set; }
}
