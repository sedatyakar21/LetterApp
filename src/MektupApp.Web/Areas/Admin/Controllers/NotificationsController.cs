using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Application.Customers;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class NotificationsIndexViewModel
{
    public required NotificationSettingsDto Settings { get; init; }
    public required PagedResult<NotificationRowDto> History { get; init; }
    public NotificationChannel? Channel { get; init; }
    public NotificationStatus? Status { get; init; }
    public required PasswordResetOptionsDto PasswordReset { get; init; }
}

public sealed class PushBroadcastForm
{
    public string? Title { get; set; }
    public string? Body { get; set; }
    public PushBroadcastTarget Target { get; set; }
    public string? Emails { get; set; }
    public PushBroadcastScreen Screen { get; set; }

    public PushBroadcastCommand ToCommand() => new(Title, Body, Target, Emails, Screen);
}

public sealed class PushBroadcastViewModel
{
    public required PushBroadcastForm Form { get; init; }
    public required (int Customers, int Devices) Audience { get; init; }
    public bool Simulation { get; init; }
    /// <summary>Dolu ise onay adımı: kaç üyeye / cihaza gideceği gösterilir.</summary>
    public PushBroadcastSummary? Summary { get; init; }
    public IReadOnlyList<PushTemplateDto> Templates { get; init; } = [];
}

/// <summary>SMS / e-posta / anlık bildirim ayarları, şifremi unuttum yöntemleri, gönderim geçmişi ve test gönderimi.</summary>
public class NotificationsController(NotificationAdminService notifications, PasswordResetService passwordResets,
    PushBroadcastService broadcasts, IAdminQueries queries, PushTemplateService templates) : AdminControllerBase
{
    /// <summary>Anlık bildirim gönder (duyuru). <paramref name="email"/>: üye sayfasından gelindiyse o üye seçili gelir.</summary>
    /// <param name="siparis">Siparişler listesinde seçilen siparişler: sahiplerinin e-posta adresleri doldurulur.</param>
    public async Task<IActionResult> Broadcast(string? email, Guid[]? siparis, CancellationToken ct)
    {
        if (siparis is { Length: > 0 })
        {
            var emails = await queries.GetCustomerEmailsForLettersAsync(siparis, ct);
            email = string.Join(", ", new[] { email }.Concat(emails).Where(e => !string.IsNullOrWhiteSpace(e)));
        }
        return View(await BroadcastModelAsync(new PushBroadcastForm
        {
            Target = string.IsNullOrWhiteSpace(email) ? PushBroadcastTarget.All : PushBroadcastTarget.Selected,
            Emails = email
        }, null, ct));
    }

    /// <param name="confirm">false: yalnızca özet (kaç üye / cihaz) gösterilir; true: kuyruğa eklenir.</param>
    [HttpPost]
    public async Task<IActionResult> Broadcast(PushBroadcastForm form, bool confirm, CancellationToken ct)
    {
        try
        {
            if (!confirm)
                return View(await BroadcastModelAsync(form, await broadcasts.PrepareAsync(form.ToCommand(), ct), ct));
            var sent = await broadcasts.SendAsync(form.ToCommand(), ct);
            return BackWith($"Anlık bildirim {sent.Customers} üyenin {sent.Devices} cihazı için kuyruğa eklendi; kısa süre içinde gönderilir.",
                Url.Action(nameof(Index), new { kanal = NotificationChannel.Push })!);
        }
        catch (Exception ex) when (ex is AppException or DomainException)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(await BroadcastModelAsync(form, null, ct));
        }
    }

    /// <summary>Formdaki başlık / metin / ekranı şablon olarak kaydeder (aynı adda varsa üzerine yazar); form olduğu gibi kalır.</summary>
    [HttpPost]
    public async Task<IActionResult> SaveTemplate(PushBroadcastForm form, string? templateName, CancellationToken ct)
    {
        try
        {
            var (_, updated) = await templates.SaveAsync(templateName, form.Title, form.Body, form.Screen, ct);
            TempData["Success"] = updated ? $"\"{templateName!.Trim()}\" şablonu güncellendi." : $"\"{templateName!.Trim()}\" şablonu kaydedildi.";
        }
        catch (Exception ex) when (ex is AppException or DomainException)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
        }
        return View(nameof(Broadcast), await BroadcastModelAsync(form, null, ct));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteTemplate(Guid templateId, PushBroadcastForm form, CancellationToken ct)
    {
        try
        {
            TempData["Success"] = $"\"{await templates.DeleteAsync(templateId, ct)}\" şablonu silindi.";
        }
        catch (AppException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
        }
        return View(nameof(Broadcast), await BroadcastModelAsync(form, null, ct));
    }

    private async Task<PushBroadcastViewModel> BroadcastModelAsync(PushBroadcastForm form, PushBroadcastSummary? summary, CancellationToken ct) =>
        new()
        {
            Form = form,
            Audience = await broadcasts.GetAudienceAsync(ct),
            Simulation = (await notifications.GetSettingsAsync(ct)).PushSimulation,
            Summary = summary,
            Templates = await templates.ListAsync(ct)
        };

    /// <summary>Şifremi unuttum: e-posta bağlantısı, SMS kodu ve WhatsApp kodu ayrı ayrı açılıp kapatılır.</summary>
    [HttpPost]
    public async Task<IActionResult> PasswordReset(bool emailEnabled, bool smsEnabled, bool whatsAppEnabled, CancellationToken ct)
    {
        await passwordResets.UpdateSettingsAsync(emailEnabled, smsEnabled, User.Identity?.Name ?? "yönetici", ct, whatsAppEnabled);
        var open = new[] { (emailEnabled, "e-posta"), (smsEnabled, "SMS"), (whatsAppEnabled, "WhatsApp") }
            .Where(m => m.Item1).Select(m => m.Item2).ToList();
        var state = open.Count == 0
            ? "kapalı (üyeler şifrelerini sıfırlayamaz)"
            : string.Join(", ", open) + " açık";
        return BackWith($"Şifremi unuttum ayarı kaydedildi: {state}.", Url.Action(nameof(Index))!);
    }

    /// <summary>Yeni üyelikte onay kodu: e-posta, SMS ya da WhatsApp.</summary>
    [HttpPost]
    public async Task<IActionResult> RegistrationCode(PasswordResetMethod method, CancellationToken ct)
    {
        await passwordResets.UpdateRegistrationCodeMethodAsync(method, User.Identity?.Name ?? "yönetici", ct);
        var where = method switch
        {
            PasswordResetMethod.Sms => "SMS ile cep telefonuna",
            PasswordResetMethod.WhatsApp => "WhatsApp'tan cep telefonuna",
            _ => "e-posta adresine"
        };
        return BackWith($"Üyelik onay kodu artık {where} gönderilecek.",
            Url.Action(nameof(Index))! + "#registration-code");
    }

    private const int PageSize = 25;

    /// <summary>Ayarlarda gösterilen türler (sıra ekrandaki sıradır).</summary>
    public static readonly NotificationType[] Types =
    [
        NotificationType.Welcome, NotificationType.BankTransferInstructions, NotificationType.OrderPaid,
        NotificationType.LetterShipped, NotificationType.LetterDelivered,
        NotificationType.OrderCancelled, NotificationType.PointsEarned, NotificationType.ReferralPointsEarned,
        NotificationType.InvoiceAdded
    ];

    /// <summary>Anlık bildirim gönderilebilen türler (hoş geldiniz yok: cihaz kaydı girişten sonra yapılır).</summary>
    public static readonly NotificationType[] PushTypes = Types.Where(t => t != NotificationType.Welcome).ToArray();

    /// <summary>WhatsApp şablonu olan türler ("önce anlık bildirim, yoksa WhatsApp").</summary>
    public static readonly NotificationType[] WhatsAppTypes = Types.Where(t => NotificationSettings.WhatsAppCapableTypes.HasFlag(t)).ToArray();

    public async Task<IActionResult> Index(NotificationChannel? kanal, NotificationStatus? durum, int page = 1, CancellationToken ct = default) =>
        View(new NotificationsIndexViewModel
        {
            Settings = await notifications.GetSettingsAsync(ct),
            History = await notifications.SearchAsync(kanal, durum, page, PageSize, ct),
            Channel = kanal,
            Status = durum,
            PasswordReset = await passwordResets.GetOptionsAsync(ct)
        });

    /// <param name="sms">İşaretli SMS türleri (bayrak değerleri).</param>
    /// <param name="email">İşaretli e-posta türleri.</param>
    /// <param name="push">İşaretli anlık bildirim türleri.</param>
    /// <param name="whatsApp">"Önce anlık bildirim, yoksa WhatsApp" işaretli türler.</param>
    [HttpPost]
    public async Task<IActionResult> Settings(int[]? sms, int[]? email, int[]? push, int[]? whatsApp, CancellationToken ct)
    {
        await notifications.UpdateSettingsAsync(Combine(sms), Combine(email), ct, Combine(push, PushTypes), Combine(whatsApp, WhatsAppTypes));
        return BackWith("Bildirim ayarları kaydedildi.", Url.Action(nameof(Index))!);
    }

    /// <param name="emails">Virgülle ayrılmış yönetici adresleri.</param>
    /// <param name="types">İşaretli yönetici olayları (yeni üyelik / yeni sipariş / onaylanmamış üyelik).</param>
    [HttpPost]
    /// <param name="birthdayHour">Doğum günü hatırlatma saati (0–23).</param>
    public async Task<IActionResult> AdminSettings(string? emails, int[]? types, int? birthdayHour, CancellationToken ct)
    {
        var flags = (types ?? []).Select(v => (NotificationType)v).Where(t => NotificationSettings.AdminTypeMask.HasFlag(t) && t != NotificationType.None)
            .Aggregate(NotificationType.None, (a, t) => a | t);
        await notifications.UpdateAdminSettingsAsync(emails, flags, ct, birthdayHour);
        return BackWith("Yönetici bildirim ayarları kaydedildi.", Url.Action(nameof(Index))! + "#admin-notifications");
    }

    [HttpPost]
    public async Task<IActionResult> Test(NotificationChannel channel, string? recipient, CancellationToken ct)
    {
        var count = await notifications.SendTestAsync(channel, recipient ?? string.Empty, ct);
        var what = channel switch
        {
            NotificationChannel.Sms => "SMS'i",
            NotificationChannel.Email => "e-postası",
            _ => count > 1 ? $"anlık bildirimi ({count} cihaz)" : "anlık bildirimi"
        };
        return BackWith($"Test {what} kuyruğa eklendi; birkaç saniye içinde gönderilir.", Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct)
    {
        await notifications.RetryAsync(id, ct);
        return BackWith("Bildirim yeniden kuyruğa alındı.", Url.Action(nameof(Index))!);
    }

    /// <summary>E-postanın HTML halini gösterir. Sayfa betik çalıştıramaz (CSP sandbox).</summary>
    public async Task<IActionResult> Preview(Guid id, CancellationToken ct)
    {
        var html = await notifications.GetEmailHtmlAsync(id, ct);
        if (html is null) return NotFound();
        Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; img-src * data:; style-src 'unsafe-inline'";
        return Content(html, "text/html; charset=utf-8");
    }

    // Yalnızca tanımlı türler kabul edilir; formdan gelen başka sayılar yok sayılır.
    private static NotificationType Combine(int[]? values, NotificationType[]? allowed = null) =>
        (values ?? []).Select(v => (NotificationType)v).Where((allowed ?? Types).Contains).Aggregate(NotificationType.None, (a, t) => a | t);
}
