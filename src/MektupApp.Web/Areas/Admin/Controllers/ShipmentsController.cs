using System.Globalization;
using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Application.Letters;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class ShipmentsIndexViewModel
{
    public required CarrierSettingsDto Settings { get; init; }
    public required string CarrierName { get; init; }
    public required string CarrierLabel { get; init; }
    public required PagedResult<AdminLetterRowDto> Result { get; init; }
    public required LetterStatus Status { get; init; }
    public string? Query { get; init; }
    public required int AwaitingCount { get; init; }
    public required int ShippedCount { get; init; }
}

public sealed class ShipmentEditViewModel
{
    public required LetterDetailsDto Letter { get; init; }
    public required bool IntegrationEnabled { get; init; }
    public required string CarrierName { get; init; }
    /// <summary>Kargo hareketleri (postaya verildikten sonraki geçmiş kayıtları), en yeni üstte.</summary>
    public required IReadOnlyList<StatusChangeDto> Movements { get; init; }
}

/// <summary>
/// Kargo takibi: PTT entegrasyonunu açıp kapatma, takip numarasını ve kargo hareketlerini elle girme.
/// Entegrasyon kapalıyken gönderi kaydı / barkod / hareket sorgusu PTT'ye gitmez.
/// </summary>
public class ShipmentsController(IAdminQueries queries, FulfillmentService fulfillment, CarrierShippingService shipping) : AdminControllerBase
{
    public async Task<IActionResult> Index(LetterStatus status = LetterStatus.InProduction, string? q = null, int page = 1, CancellationToken ct = default)
    {
        if (status is not (LetterStatus.InProduction or LetterStatus.Shipped)) status = LetterStatus.InProduction;
        var counts = await queries.CountLettersByStatusAsync(ct);
        return View(new ShipmentsIndexViewModel
        {
            Settings = await shipping.GetSettingsAsync(ct),
            CarrierName = shipping.CarrierName,
            CarrierLabel = shipping.EnvironmentLabel,
            Result = await queries.SearchLettersAsync(new LetterSearchCriteria(status, q, Page: page), ct),
            Status = status,
            Query = q,
            AwaitingCount = counts.GetValueOrDefault(LetterStatus.InProduction),
            ShippedCount = counts.GetValueOrDefault(LetterStatus.Shipped)
        });
    }

    [HttpPost]
    public async Task<IActionResult> Integration(bool enabled, CancellationToken ct)
    {
        var by = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "yönetici";
        await shipping.SetIntegrationEnabledAsync(enabled, by, ct);
        return BackWith(enabled
            ? $"{shipping.CarrierName} entegrasyonu açıldı: gönderi kaydı, barkod ve hareketler {shipping.CarrierName}'den otomatik alınır."
            : $"{shipping.CarrierName} entegrasyonu kapatıldı: takip numarası ve hareketleri bu ekrandan elle girin.",
            Url.Action(nameof(Index))!);
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var letter = await fulfillment.GetAsync(id, ct);
        return View(new ShipmentEditViewModel
        {
            Letter = letter,
            IntegrationEnabled = await shipping.IsIntegrationEnabledAsync(ct),
            CarrierName = shipping.CarrierName,
            Movements = letter.History
                .Where(h => h.Status is LetterStatus.Shipped or LetterStatus.Delivered)
                .OrderByDescending(h => h.At)
                .ToList()
        });
    }

    /// <summary>Basımdaki mektubu elle girilen takip numarasıyla postaya verir (müşteriye SMS gider).</summary>
    [HttpPost]
    public async Task<IActionResult> Ship(Guid id, string? trackingCode, CancellationToken ct)
    {
        await fulfillment.ShipAsync(id, trackingCode ?? "", ct);
        return BackWith("Takip numarası kaydedildi, mektup postaya verildi; müşteriye SMS gönderildi.", EditUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> TrackingCode(Guid id, string? trackingCode, CancellationToken ct)
    {
        await fulfillment.CorrectTrackingCodeAsync(id, trackingCode ?? "", ct);
        return BackWith("Takip numarası güncellendi.", EditUrl(id));
    }

    /// <param name="date">yyyy-MM-dd (Türkiye saati)</param>
    /// <param name="time">HH:mm (Türkiye saati)</param>
    [HttpPost]
    public async Task<IActionResult> Movement(Guid id, string? description, string? location, string? date, string? time, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new AppException("Hareket açıklamasını girin.");
        if (!DateTime.TryParseExact($"{date} {time}", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            throw new AppException("Hareket tarihini ve saatini girin.");

        await fulfillment.AddMovementAsync(id, description, location, TurkeyTime.ToUtc(local), ct);
        return BackWith("Hareket eklendi; müşterinin takip sayfasında görünür.", EditUrl(id));
    }

    [HttpPost]
    public async Task<IActionResult> Deliver(Guid id, string? deliveredTo, CancellationToken ct)
    {
        await fulfillment.MarkDeliveredAsync(id, deliveredTo, ct);
        return BackWith("Mektup teslim edildi olarak işaretlendi.", EditUrl(id));
    }

    private string EditUrl(Guid id) => Url.Action(nameof(Edit), new { id })!;
}
