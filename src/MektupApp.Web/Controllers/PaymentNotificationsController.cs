using MektupApp.Application.Abstractions;
using MektupApp.Application.Payments;
using MektupApp.Infrastructure.Payments;
using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MektupApp.Web.Controllers;

/// <summary>
/// Ödeme sağlayıcısından gelen sunucudan sunucuya bildirimler ve geliştirme için simülasyon ödeme sayfası.
/// </summary>
public class PaymentNotificationsController(
    PaymentService payments,
    IPaymentProviders providers,
    ILogger<PaymentNotificationsController> logger) : Controller
{
    /// <summary>Simülasyon sayfaları yalnızca aktif sağlayıcı simülasyonken açılır.</summary>
    private IPaymentProvider provider => providers.Active;

    /// <summary>
    /// PayTR "Bildirim URL" (Mağaza Paneli → Destek &amp; Kurulum → Ayarlar): https://alanadiniz/odeme/paytr/bildirim
    /// Kurallar (PayTR): giriş istemez, oturum kullanmaz, hash doğrulanır, yanıt sadece "OK" metnidir;
    /// aynı bildirim birden fazla gelebilir, tekrarlar için de "OK" dönülür.
    /// </summary>
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost("odeme/paytr/bildirim")]
    public async Task<IActionResult> PayTrNotification(CancellationToken ct)
    {
        // Aktif sağlayıcı değiştirilmiş olsa da PayTR'nin geç gelen bildirimi işlenir.
        if (providers.Get(PaymentProviderCatalog.PayTr) is not { } payTr) return NotFound();
        var form = (await Request.ReadFormAsync(ct)).ToDictionary(k => k.Key, v => v.Value.ToString());
        var notification = payTr.VerifyNotification(form);
        if (notification is null)
        {
            // Hash tutmuyor: istek PayTR'den gelmiyor olabilir. İşlem yapma; PayTR'ye de "OK" deme.
            return BadRequest("PAYTR notification failed: bad hash");
        }

        PaymentCompletion result;
        try
        {
            result = await payments.CompleteAsync(notification, ct);
        }
        catch (Domain.Common.DomainException ex)
        {
            // Ör. tahsil edilen tutar beklenenden az: otomatik işlem yapılmaz, elle incelenmeli.
            // "OK" dönülür ki PayTR aynı hatalı bildirimi sürekli tekrar etmesin.
            logger.LogCritical(ex, "PayTR bildirimi işlenemedi, elle incelenmeli: {Oid}", notification.MerchantOid);
            return Content("OK", "text/plain");
        }
        logger.LogInformation("PayTR bildirimi: {Oid} başarı={Success} → {Result}", notification.MerchantOid, notification.Success, result);
        if (result == PaymentCompletion.LateSuccessRefundFailed)
            logger.LogError("Geç gelen ödeme iade edilemedi, elle iade gerekiyor: {Oid}", notification.MerchantOid);

        return Content("OK", "text/plain");
    }

    /// <summary>
    /// Ortak ödeme sayfalarının dönüş adresi (callbackUrl; ödeme başlarken otomatik verilir):
    /// PTT Akıllı Esnaf → /odeme/ptt/donus, iyzico → /odeme/iyzico/donus (iyzico "token" alanını POST eder),
    /// Garanti BBVA → /odeme/garanti/donus (sonuç sayfası "n" parametresinde base64url).
    /// Sonuç müşterinin tarayıcısıyla gelir, bu yüzden formdaki sonuca güvenilmez: ödeme sağlayıcıya sorgulanır
    /// (ConfirmReturnAsync). Ardından müşteri ödeme sonucu sayfasına (next) yönlenir.
    /// Oturum çerezi gerekmez (istek sağlayıcının sayfasından gelir).
    /// </summary>
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [EnableRateLimiting(PasswordResetRateLimit.PaymentReturnPolicy)]
    [AcceptVerbs("GET", "POST", Route = "odeme/ptt/donus")]
    [AcceptVerbs("GET", "POST", Route = "odeme/iyzico/donus")]
    [AcceptVerbs("GET", "POST", Route = "odeme/garanti/donus")]
    public async Task<IActionResult> PttReturn(string? oid, string? next, string? n, CancellationToken ct)
    {
        // Garanti: sonuç sayfası yüzde kodlamasız taşınır (bkz. GarantiPaymentProvider.ReturnUrl).
        next ??= GarantiPaymentProvider.DecodeNext(n);

        // Dönüş adresi hangi sağlayıcınınsa sonuç ona sorulur (aktif sağlayıcı bu arada değiştirilmiş olabilir).
        var path = Request.Path.Value ?? string.Empty;
        var key = path.Contains("/garanti/", StringComparison.OrdinalIgnoreCase) ? PaymentProviderCatalog.Garanti
            : path.Contains("/iyzico/", StringComparison.OrdinalIgnoreCase) ? PaymentProviderCatalog.Iyzico
            : PaymentProviderCatalog.PttAkilliEsnaf;
        if (providers.Get(key) is not { } provider)
        {
            logger.LogWarning("{Key} dönüşü geldi ama sağlayıcı sunucuda tanımlı değil: {Oid}", key, oid);
            return Redirect(SafeLocalUrl(next));
        }

        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Request.HasFormContentType)
            foreach (var (field, value) in await Request.ReadFormAsync(ct))
                data[field] = value.ToString();
        if (!string.IsNullOrWhiteSpace(oid)) data.TryAdd("oid", oid);

        PaymentNotification? notification = null;
        try
        {
            notification = await provider.ConfirmReturnAsync(data, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "{Provider} dönüşü doğrulanamadı: {Oid}", provider.Name, oid);
        }

        if (notification is null)
            // Sonuç henüz kesin değil (sorgu başarısız / kayıt yok): sonuç sayfası durumu yoklar,
            // kalan belirsizliği süresi dolan ödeme kontrolü PTT'ye sorarak kapatır.
            logger.LogWarning("{Provider} dönüşü sorgulamayla doğrulanamadı: {Oid}", provider.Name, oid);
        else
        {
            try
            {
                var result = await payments.CompleteAsync(notification, ct);
                logger.LogInformation("{Provider} dönüşü: {Oid} başarı={Success} → {Result}", provider.Name, notification.MerchantOid, notification.Success, result);
                if (result == PaymentCompletion.LateSuccessRefundFailed)
                    logger.LogError("Geç gelen ödeme iade edilemedi, elle iade gerekiyor: {Oid}", notification.MerchantOid);
            }
            catch (Domain.Common.DomainException ex)
            {
                logger.LogCritical(ex, "{Provider} ödemesi işlenemedi, elle incelenmeli: {Oid}", provider.Name, notification.MerchantOid);
            }
        }

        return Redirect(SafeLocalUrl(next));
    }

    /// <summary>
    /// Garanti BBVA ortak ödeme sayfasına geçiş: banka sayfası bir POST formuyla açılır, bu sayfa imzalı formu
    /// (tutar sunucudaki ödeme kaydından) hazırlayıp tarayıcıyla bankaya otomatik gönderir. Oturum gerekmez
    /// (mobil uygulama içi tarayıcı); yalnızca bekleyen Garanti ödemesi için çalışır.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(PasswordResetRateLimit.PaymentReturnPolicy)]
    [HttpGet("odeme/garanti/yonlendir/{oid}")]
    public async Task<IActionResult> GarantiRedirect(string oid, string? next, CancellationToken ct)
    {
        if (providers.Get(PaymentProviderCatalog.Garanti) is not GarantiPaymentProvider garanti) return NotFound();
        var checkout = await payments.GetOpenCheckoutAsync(oid, garanti.Name, ct);
        if (checkout is null)
            // Deneme kapanmış (ödendi / süresi doldu / yenisi başlatıldı): müşteri sonuç sayfasına döner.
            return Redirect(SafeLocalUrl(next));

        var resultUrl = SafeLocalUrl(next);
        if (resultUrl.StartsWith('/')) resultUrl = $"{Request.Scheme}://{Request.Host}{resultUrl}";
        var form = garanti.BuildForm(checkout.MerchantOid, checkout.Amount, checkout.Email,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1", resultUrl);

        var enc = System.Text.Encodings.Web.HtmlEncoder.Default;
        var html = new System.Text.StringBuilder()
            .Append("<!doctype html><html lang=\"tr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
            .Append("<meta name=\"robots\" content=\"noindex\"><title>Güvenli ödeme sayfasına yönlendiriliyor…</title></head>")
            .Append("<body style=\"font-family:sans-serif;text-align:center;padding:3rem 1rem;color:#333\">")
            .Append("<p>Garanti BBVA güvenli ödeme sayfasına yönlendiriliyorsunuz…</p>")
            .Append("<form id=\"garanti\" method=\"post\" action=\"").Append(enc.Encode(form.ActionUrl)).Append("\">");
        foreach (var (name, value) in form.Fields)
            html.Append("<input type=\"hidden\" name=\"").Append(enc.Encode(name)).Append("\" value=\"").Append(enc.Encode(value)).Append("\">");
        html.Append("<noscript><button type=\"submit\">Ödeme sayfasına devam et</button></noscript></form>")
            .Append("<script>document.getElementById('garanti').submit();</script></body></html>");

        Response.Headers.CacheControl = "no-store";
        return Content(html.ToString(), "text/html; charset=utf-8");
    }

    /// <summary>Açık yönlendirmeyi önler: yalnızca göreli adres veya bu sitenin adresi kabul edilir.</summary>
    private string SafeLocalUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "/";
        if (Url.IsLocalUrl(url)) return url;
        return Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https"
               && string.Equals(u.Host, Request.Host.Host, StringComparison.OrdinalIgnoreCase)
            ? u.ToString()
            : "/";
    }

    // ---------------- Simülasyon (sadece Payment:Provider = Simulation) ----------------

    /// <param name="cerceve">1: Mektup Yaz ekranının Ödeme sekmesinde çerçeve içinde (sade görünüm, sonuç çerçeveden çıkar).</param>
    [Authorize]
    [HttpGet("odeme/simulasyon/{oid}")]
    public async Task<IActionResult> Simulation(string oid, int? cerceve, CancellationToken ct)
    {
        if (!provider.IsSimulation) return NotFound();
        var status = await payments.GetStatusAsync(oid, User.GetCustomerId(), ct);
        ViewBag.Embedded = cerceve == 1;
        return status is null ? NotFound() : View(status);
    }

    [Authorize]
    [HttpPost("odeme/simulasyon/{oid}")]
    public async Task<IActionResult> Simulation(string oid, string result, int? cerceve, CancellationToken ct)
    {
        if (!provider.IsSimulation) return NotFound();
        var status = await payments.GetStatusAsync(oid, User.GetCustomerId(), ct);
        if (status is null) return NotFound();

        // PayTR'nin sunucuya göndereceği bildirimi taklit et (uygulama içi; dışarıdan bildirim kabul edilmez).
        var success = result == "success";
        await payments.CompleteAsync(new PaymentNotification(oid, success, status.Amount,
            success ? null : "Simülasyon: banka işlemi reddetti (kod 0)", IsTest: true), ct);

        return RedirectToAction("PaymentResult", "Letters", new { id = status.LetterId, oid, cerceve = cerceve == 1 ? 1 : (int?)null });
    }
}
