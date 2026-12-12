using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Pricing;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class CalendarForm
{
    [Display(Name = "Müşterilere sun (Ekstralar adımında göster)")]
    public bool Enabled { get; set; }

    [Range(0, 100000, ErrorMessage = "Geçerli bir tutar girin."), Display(Name = "Takvim ücreti (KDV hariç, ₺)")]
    public decimal Price { get; set; }

    [Display(Name = "Belirli sayıda ek varsa ücretsiz olsun")]
    public bool FreeRule { get; set; }

    [Range(1, 100, ErrorMessage = "1 ile 100 arasında bir sayı girin."), Display(Name = "En az ek sayısı (fotoğraf + belge + kartpostal)")]
    public int FreeMinExtras { get; set; } = 3;

    [StringLength(PricingSettings.CalendarTitleMax), Display(Name = "Başlık")]
    public string? Title { get; set; }

    [StringLength(PricingSettings.CalendarDescriptionMax), Display(Name = "Açıklama")]
    public string? Description { get; set; }

    [Display(Name = "Önizleme görseli (müşteriye gösterilir)")]
    public IFormFile? Preview { get; set; }

    [Display(Name = "Baskı dosyası (PDF / görsel)")]
    public IFormFile? PrintFile { get; set; }

    // Gösterim için
    public bool HasPreview { get; set; }
    public string? PrintFileName { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public decimal VatRate { get; set; }

    public static CalendarForm From(CalendarOfferDto c) => new()
    {
        Enabled = c.Enabled,
        Price = c.Price,
        FreeRule = c.FreeMinExtras > 0,
        FreeMinExtras = c.FreeMinExtras > 0 ? c.FreeMinExtras : 3,
        Title = c.TitleOverride,
        Description = c.Description,
        HasPreview = c.HasPreview,
        PrintFileName = c.PrintFileName,
        UpdatedAt = c.UpdatedAt,
        VatRate = c.VatRate
    };
}

/// <summary>
/// Ekstralar adımındaki "Takvim ekle" seçeneği: aç / kapa, ücret, "en az N ek varsa ücretsiz" kuralı,
/// müşteriye gösterilen önizleme görseli ve basılacak dosya (yıl değişince yenisi yüklenir).
/// </summary>
public class CalendarController(PricingService pricing) : AdminControllerBase
{
    private const long MaxRequestBytes = PricingService.MaxCalendarPrintBytes + 6 * 1024 * 1024;

    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(CalendarForm.From(await pricing.GetCalendarAsync(ct)));

    [HttpPost, RequestSizeLimit(MaxRequestBytes), RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<IActionResult> Index(CalendarForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid) return await ViewAsync(form, ct);
        try
        {
            // Önce dosyalar: ilk kez açılırken önizleme aynı formla yüklenebilsin.
            if (form.Preview is { Length: > 0 } preview)
            {
                await using var s = preview.OpenReadStream();
                await pricing.ReplaceCalendarPreviewAsync(s, preview.FileName, preview.Length, ct);
            }
            if (form.PrintFile is { Length: > 0 } print)
            {
                await using var s = print.OpenReadStream();
                await pricing.ReplaceCalendarPrintAsync(s, print.FileName, print.Length, ct);
            }
            var by = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "yönetici";
            await pricing.UpdateCalendarAsync(form.Enabled, form.Price, form.FreeRule ? form.FreeMinExtras : 0,
                form.Title, form.Description, by, ct);
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return await ViewAsync(form, ct);
        }

        TempData["Success"] = "Takvim ayarları kaydedildi.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Basılacak takvim dosyası (sipariş hazırlarken indirilir).</summary>
    public async Task<IActionResult> PrintFile(CancellationToken ct)
    {
        var file = await pricing.OpenCalendarPrintAsync(ct);
        if (file is null) return NotFound();
        new FileExtensionContentTypeProvider().TryGetContentType(file.Value.Key, out var contentType);
        return File(file.Value.Stream, contentType ?? "application/octet-stream", file.Value.FileName);
    }

    /// <summary>Hata durumunda yüklü dosya bilgileri yeniden okunur (form yalnızca girilen alanları taşır).</summary>
    private async Task<IActionResult> ViewAsync(CalendarForm form, CancellationToken ct)
    {
        var c = await pricing.GetCalendarAsync(ct);
        form.HasPreview = c.HasPreview;
        form.PrintFileName = c.PrintFileName;
        form.UpdatedAt = c.UpdatedAt;
        form.VatRate = c.VatRate;
        return View("Index", form);
    }
}
