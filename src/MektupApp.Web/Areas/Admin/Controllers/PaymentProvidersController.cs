using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

/// <summary>
/// Kart ödemesinde kullanılan sanal POS / ödeme sağlayıcısının seçimi (ör. gece iyzico, gündüz Garanti BBVA).
/// Seçim yalnızca yeni ödemeleri etkiler; açık ödemeler ve iadeler ödemeyi alan sağlayıcıyla yürür.
/// </summary>
public class PaymentProvidersController(IPaymentProviders providers) : AdminControllerBase
{
    private string AdminName => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "yönetici";

    public async Task<IActionResult> Index(CancellationToken ct) => View(await providers.GetSelectionAsync(ct));

    [HttpPost]
    public async Task<IActionResult> Index(string? provider, CancellationToken ct)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(provider)) throw new AppException("Lütfen bir ödeme sağlayıcısı seçin.");
            await providers.SelectAsync(provider, AdminName, ct);
            var selected = (await providers.GetSelectionAsync(ct)).Available
                .FirstOrDefault(p => p.Key.Equals(provider, StringComparison.OrdinalIgnoreCase));
            TempData["Success"] = $"Kart ödemeleri artık {selected?.Name ?? provider} ile alınacak. Başlamış ödemeler ve iadeler, " +
                                  "ödemeyi alan sağlayıcıyla tamamlanır.";
        }
        catch (Exception ex) when (ex is AppException or DomainException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }
}
