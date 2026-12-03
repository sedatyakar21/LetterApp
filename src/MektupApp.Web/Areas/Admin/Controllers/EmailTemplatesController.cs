using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class EmailTemplateForm
{
    public EmailTemplateKey Key { get; set; }

    [Display(Name = "Konu"), Required(ErrorMessage = "Konu gerekli."), StringLength(EmailTemplate.SubjectMax, ErrorMessage = "Konu en fazla {1} karakter olabilir.")]
    public string Subject { get; set; } = string.Empty;

    [Display(Name = "Başlık"), Required(ErrorMessage = "Başlık gerekli."), StringLength(EmailTemplate.HeadingMax, ErrorMessage = "Başlık en fazla {1} karakter olabilir.")]
    public string Heading { get; set; } = string.Empty;

    [Display(Name = "Metin"), Required(ErrorMessage = "Metin gerekli."), StringLength(EmailTemplate.BodyMax, ErrorMessage = "Metin en fazla {1} karakter olabilir.")]
    public string Body { get; set; } = string.Empty;

    [Display(Name = "Buton yazısı"), Required(ErrorMessage = "Buton yazısı gerekli."), StringLength(EmailTemplate.ButtonTextMax, ErrorMessage = "Buton yazısı en fazla {1} karakter olabilir.")]
    public string ButtonText { get; set; } = string.Empty;

    public string? TestRecipient { get; set; }

    // Görüntüleme için (formdan okunmaz)
    public EmailTemplateDefinition? Definition { get; set; }
    public bool IsCustomized { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public EmailTemplateText ToText() => new(Subject ?? "", Heading ?? "", Body ?? "", ButtonText ?? "");
}

/// <summary>Yönetim → E-posta Şablonları: müşteriye ve yöneticiye giden e-postaların metinleri.</summary>
public class EmailTemplatesController(EmailTemplateService templates) : AdminControllerBase
{
    private string By => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "yönetici";

    public async Task<IActionResult> Index(CancellationToken ct) => View(await templates.ListAsync(ct));

    public async Task<IActionResult> Edit(EmailTemplateKey id, CancellationToken ct)
    {
        if (!Enum.IsDefined(id)) return NotFound();
        var form = new EmailTemplateForm { Key = id, TestRecipient = User.FindFirstValue(ClaimTypes.Email) };
        await FillAsync(form, overwriteText: true, ct);
        return View(form);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(EmailTemplateForm form, CancellationToken ct)
    {
        if (!Enum.IsDefined(form.Key)) return NotFound();
        if (ModelState.IsValid)
        {
            try
            {
                await templates.SaveAsync(form.Key, form.ToText(), By, ct);
                TempData["Success"] = "Şablon kaydedildi. Bundan sonraki e-postalar bu metinle gönderilir.";
                return RedirectToAction(nameof(Edit), new { id = form.Key });
            }
            catch (AppException ex) { ModelState.AddModelError(string.Empty, ex.Message); }
        }
        await FillAsync(form, overwriteText: false, ct);
        return View(form);
    }

    [HttpPost]
    public async Task<IActionResult> Reset(EmailTemplateKey id, CancellationToken ct)
    {
        if (!Enum.IsDefined(id)) return NotFound();
        await templates.ResetAsync(id, ct);
        TempData["Success"] = "Şablon varsayılan metne döndürüldü.";
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Kayıtlı (ya da varsayılan) metnin önizlemesi: düzenleme sayfası ilk açıldığında çerçevede gösterilir.</summary>
    public async Task<IActionResult> Preview(EmailTemplateKey id, CancellationToken ct)
    {
        if (!Enum.IsDefined(id)) return NotFound();
        var current = await templates.GetAsync(id, ct);
        return PreviewHtml(templates.Preview(id, current.Text));
    }

    /// <summary>Formdaki (kaydedilmemiş) metnin önizlemesi; "Önizle" butonu sonucu çerçeveye yükler.</summary>
    [HttpPost, ActionName("Preview")]
    public IActionResult PreviewDraft(EmailTemplateForm form)
    {
        if (!Enum.IsDefined(form.Key)) return NotFound();
        try { return PreviewHtml(templates.Preview(form.Key, form.ToText())); }
        catch (AppException ex)
        {
            return PreviewHtml(new NotificationContent(NotificationType.None, "", "", "",
                $"<!doctype html><html lang=\"tr\"><body style=\"font-family:Arial,sans-serif;color:#8E2235;padding:16px\">{System.Net.WebUtility.HtmlEncode(ex.Message)}</body></html>"));
        }
    }

    /// <summary>Formdaki metni örnek değerlerle test adresine gönderir (kaydetmez).</summary>
    [HttpPost]
    public async Task<IActionResult> Test(EmailTemplateForm form, CancellationToken ct)
    {
        if (!Enum.IsDefined(form.Key)) return NotFound();
        try
        {
            await templates.SendTestAsync(form.Key, form.ToText(), form.TestRecipient ?? string.Empty, ct);
            TempData["Success"] = $"Test e-postası {form.TestRecipient} adresine kuyruğa eklendi (kaydedilmemiş metinle, örnek değerlerle).";
        }
        catch (AppException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Edit), new { id = form.Key });
    }

    private async Task FillAsync(EmailTemplateForm form, bool overwriteText, CancellationToken ct)
    {
        var current = await templates.GetAsync(form.Key, ct);
        form.Definition = current.Definition;
        form.IsCustomized = current.IsCustomized;
        form.UpdatedAt = current.UpdatedAt;
        form.UpdatedBy = current.UpdatedBy;
        if (!overwriteText) return;
        form.Subject = current.Text.Subject;
        form.Heading = current.Text.Heading;
        form.Body = current.Text.Body;
        form.ButtonText = current.Text.ButtonText;
    }

    /// <summary>E-posta HTML'i; sayfa betik çalıştıramaz (CSP sandbox), konu üstte gösterilir.</summary>
    private ContentResult PreviewHtml(NotificationContent content)
    {
        Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; img-src * data:; style-src 'unsafe-inline'";
        var html = content.EmailHtml;
        var body = html.IndexOf("<body", StringComparison.Ordinal);
        if (content.EmailSubject.Length > 0 && body >= 0)
            html = html.Insert(html.IndexOf('>', body) + 1,
                $"<div style=\"font-family:Arial,sans-serif;font-size:13px;padding:10px 14px;background:#fff;border-bottom:1px solid #E3DFD2\"><b>Konu:</b> {System.Net.WebUtility.HtmlEncode(content.EmailSubject)}</div>");
        return Content(html, "text/html; charset=utf-8");
    }
}
