using MektupApp.Application.Abstractions;
using MektupApp.Application.Payments;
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
    IPaymentProvider provider,
    ILogger<PaymentNotificationsController> logger) : Controller
{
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
        var form = (await Request.ReadFormAsync(ct)).ToDictionary(k => k.Key, v => v.Value.ToString());
        var notification = provider.VerifyNotification(form);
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
    /// PTT Akıllı Esnaf → /odeme/ptt/donus, iyzico → /odeme/iyzico/donus (iyzico "token" alanını POST eder).
    /// Sonuç müşterinin tarayıcısıyla gelir, bu yüzden formdaki sonuca güvenilmez: ödeme sağlayıcıya sorgulanır
    /// (ConfirmReturnAsync). Ardından müşteri ödeme sonucu sayfasına (next) yönlenir.
    /// Oturum çerezi gerekmez (istek sağlayıcının sayfasından gelir).
    /// </summary>
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [EnableRateLimiting(PasswordResetRateLimit.PaymentReturnPolicy)]
    [AcceptVerbs("GET", "POST", Route = "odeme/ptt/donus")]
    [AcceptVerbs("GET", "POST", Route = "odeme/iyzico/donus")]
    public async Task<IActionResult> PttReturn(string? oid, string? next, CancellationToken ct)
    {
        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Request.HasFormContentType)
            foreach (var (key, value) in await Request.ReadFormAsync(ct))
                data[key] = value.ToString();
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
