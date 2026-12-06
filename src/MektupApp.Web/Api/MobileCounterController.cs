using MektupApp.Application.Abstractions;
using MektupApp.Application.Counters;
using MektupApp.Domain.Counters;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Api;

/// <param name="Date">Sayılan an (UTC, ISO 8601).</param>
/// <param name="Mode">"Since" (geçen süre) / "Until" (kalan süre).</param>
/// <param name="Image">Fotoğraf adresi (yetkili istekle indirilir; fotoğraf değişince adres de değişir); yoksa null.</param>
public sealed record CounterApiDto(DateTime Date, CounterMode Mode, string TopText, string BottomText,
    string TopEmoji, string BottomEmoji, string? Image, DateTime UpdatedAt);

public sealed record CounterSaveRequest(DateTime Date, CounterMode Mode, string? TopText, string? BottomText, string? TopEmoji, string? BottomEmoji);

/// <summary>Özlem sayacı: web sitesindeki (/sayac) sayaçla aynı kayıt.</summary>
[Route("api/mobile/counter")]
public sealed class MobileCounterController(CounterService counters) : MobileApiController
{
    /// <summary>Üyenin sayacı; yoksa 204.</summary>
    [HttpGet]
    public async Task<ActionResult<CounterApiDto>> Get(CancellationToken ct) =>
        await counters.GetAsync(CustomerId, ct) is { } c ? ToApi(c) : NoContent();

    [HttpPut]
    public async Task<CounterApiDto> Save(CounterSaveRequest req, CancellationToken ct) =>
        ToApi(await counters.SaveAsync(CustomerId,
            new SaveCounterCommand(req.Date, req.Mode, req.TopText, req.BottomText, req.TopEmoji, req.BottomEmoji), ct));

    [HttpDelete]
    public async Task<IActionResult> Delete(CancellationToken ct)
    {
        await counters.DeleteAsync(CustomerId, ct);
        return NoContent();
    }

    [HttpPost("image")]
    [RequestSizeLimit(CounterService.MaxImageBytes + 512 * 1024)]
    public async Task<CounterApiDto> SetImage(IFormFile? image, CancellationToken ct)
    {
        if (image is null) throw new AppException("Lütfen bir fotoğraf seçin.");
        await using var stream = image.OpenReadStream();
        return ToApi(await counters.SetImageAsync(CustomerId, stream, image.Length, ct));
    }

    [HttpDelete("image")]
    public async Task<CounterApiDto> RemoveImage(CancellationToken ct) => ToApi(await counters.RemoveImageAsync(CustomerId, ct));

    [HttpGet("image")]
    public async Task<IActionResult> Image(CancellationToken ct)
    {
        if (await counters.OpenImageAsync(CustomerId, ct) is not { } file) return NotFound();
        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        return File(file.Stream, file.ContentType);
    }

    private static CounterApiDto ToApi(CounterDto c) => new(c.Date, c.Mode, c.TopText, c.BottomText, c.TopEmoji, c.BottomEmoji,
        c.ImageVersion is null ? null : $"/api/mobile/counter/image?v={c.ImageVersion}", c.UpdatedAt);
}
