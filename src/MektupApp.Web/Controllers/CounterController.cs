using MektupApp.Application.Abstractions;
using MektupApp.Application.Counters;
using MektupApp.Domain.Common;
using MektupApp.Domain.Counters;
using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Controllers;

/// <summary>
/// Özlem sayacının (/sayac) üye hesabına kaydı: sayfa bu uç noktaları fetch ile çağırır (JSON + antiforgery başlığı).
/// Sayfanın kendisi <see cref="HomeController.Counter"/>; giriş yapmamış ziyaretçinin sayacı yalnızca tarayıcıda kalır.
/// </summary>
[Authorize]
public sealed class CounterController(CounterService counters) : Controller
{
    private Guid CustomerId => User.GetCustomerId();

    public sealed record CounterRequest(DateTime Date, CounterMode Mode, string? TopText, string? BottomText, string? TopEmoji, string? BottomEmoji);

    [HttpGet("sayac/veri")]
    public async Task<IActionResult> Get(CancellationToken ct) => Json(new { counter = ToJson(await counters.GetAsync(CustomerId, ct)) });

    [HttpPost("sayac/veri")]
    public async Task<IActionResult> Save([FromBody] CounterRequest? req, CancellationToken ct)
    {
        if (req is null || !ModelState.IsValid) return BadRequest(new { message = "Sayaç bilgileri okunamadı. Tarihi kontrol edin." });
        return await Run(() => counters.SaveAsync(CustomerId,
            new SaveCounterCommand(req.Date, req.Mode, req.TopText, req.BottomText, req.TopEmoji, req.BottomEmoji), ct));
    }

    [HttpPost("sayac/foto")]
    [RequestSizeLimit(CounterService.MaxImageBytes + 512 * 1024)]
    public async Task<IActionResult> SetImage(IFormFile? image, CancellationToken ct)
    {
        if (image is null) return BadRequest(new { message = "Lütfen bir fotoğraf seçin." });
        await using var stream = image.OpenReadStream();
        return await Run(() => counters.SetImageAsync(CustomerId, stream, image.Length, ct));
    }

    [HttpPost("sayac/foto/sil")]
    public Task<IActionResult> RemoveImage(CancellationToken ct) => Run(() => counters.RemoveImageAsync(CustomerId, ct));

    [HttpPost("sayac/sil")]
    public async Task<IActionResult> Delete(CancellationToken ct)
    {
        await counters.DeleteAsync(CustomerId, ct);
        return Json(new { counter = (object?)null });
    }

    /// <summary>Sayacın fotoğrafı: yalnızca sahibine. Adres fotoğraf değişince değişir (?v=...), bu yüzden uzun süre önbelleklenir.</summary>
    [HttpGet("sayac/foto")]
    public async Task<IActionResult> Image(CancellationToken ct)
    {
        if (await counters.OpenImageAsync(CustomerId, ct) is not { } file) return NotFound();
        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        return File(file.Stream, file.ContentType);
    }

    private async Task<IActionResult> Run(Func<Task<CounterDto>> action)
    {
        try { return Json(new { counter = ToJson(await action()) }); }
        catch (Exception ex) when (ex is DomainException or AppException) { return BadRequest(new { message = ex.Message }); }
    }

    private object? ToJson(CounterDto? c) => c is null ? null : new
    {
        date = c.Date,
        mode = c.Mode == CounterMode.Until ? "until" : "since",
        top = c.TopText,
        bottom = c.BottomText,
        topEmoji = c.TopEmoji,
        bottomEmoji = c.BottomEmoji,
        image = c.ImageVersion is null ? null : Url.Action(nameof(Image), new { v = c.ImageVersion })
    };
}
