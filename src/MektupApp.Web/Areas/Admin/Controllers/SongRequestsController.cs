using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Radio;
using MektupApp.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed record SongRequestsIndexViewModel(SongRequestQueue Queue, IReadOnlyList<SongRequestRowDto> Items, int AwaitingCount);

/// <summary>
/// İstek Parçalar: ödemesi alınan istekler onaylanır ya da reddedilir. Yalnızca onaylananlar iletim saatinde radyoya gider;
/// yayın saatine kadar onaylanmayan istek iletilmez.
/// </summary>
public class SongRequestsController(SongRequestReviewService reviews) : AdminControllerBase
{
    public async Task<IActionResult> Index(SongRequestQueue queue = SongRequestQueue.AwaitingApproval, CancellationToken ct = default) =>
        View(new SongRequestsIndexViewModel(queue, await reviews.ListAsync(queue, ct), await reviews.CountAwaitingApprovalAsync(ct)));

    [HttpPost]
    public async Task<IActionResult> Approve(Guid id, string? returnUrl, CancellationToken ct)
    {
        try
        {
            await reviews.ApproveAsync(id, AdminName, ct);
            TempData["Success"] = "İstek onaylandı: iletim saatinde radyoya gönderilecek.";
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
        }
        return Back(returnUrl);
    }

    [HttpPost]
    public async Task<IActionResult> Reject(Guid id, string? reason, string? returnUrl, CancellationToken ct)
    {
        try
        {
            await reviews.RejectAsync(id, reason ?? "", AdminName, ct);
            TempData["Success"] = "İstek reddedildi: radyoya iletilmeyecek, müşteri sipariş geçmişinde sebebi görür.";
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
        }
        return Back(returnUrl);
    }

    private string AdminName => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "yönetici";

    private IActionResult Back(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
}
