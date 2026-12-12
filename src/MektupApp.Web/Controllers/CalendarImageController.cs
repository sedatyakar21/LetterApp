using MektupApp.Application.Pricing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace MektupApp.Web.Controllers;

/// <summary>Ekstralar adımında gösterilen takvim önizleme görseli (mektup formu ve mobil uygulama kullanır).</summary>
public class CalendarImageController(PricingService pricing) : Controller
{
    /// <summary>Herkese açık; adres görsel değişince değişsin diye "v" (güncelleme zamanı) parametresiyle verilir.</summary>
    [HttpGet("takvim/onizleme")]
    [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Preview(CancellationToken ct)
    {
        var file = await pricing.OpenCalendarPreviewAsync(ct);
        if (file is null) return NotFound();
        new FileExtensionContentTypeProvider().TryGetContentType(file.Value.Key, out var contentType);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Value.Stream, contentType ?? "application/octet-stream");
    }

    public static string PreviewUrl(IUrlHelper url, DateTime? updatedAt) =>
        url.Action(nameof(Preview), "CalendarImage", new { area = "", v = updatedAt?.Ticks.ToString("x") })!;
}
