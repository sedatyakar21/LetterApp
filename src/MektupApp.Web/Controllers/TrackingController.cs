using MektupApp.Application.Letters;
using MektupApp.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Controllers;

/// <summary>Gönderi takibi: giriş gerektirir; üye yalnızca kendi mektuplarını sorgulayabilir.</summary>
[Authorize]
public class TrackingController(LetterService letters) : Controller
{
    [HttpGet("takip")]
    public async Task<IActionResult> Index(string? code, CancellationToken ct)
    {
        ViewBag.Code = code;
        if (string.IsNullOrWhiteSpace(code)) return View(model: null);

        var result = await letters.TrackAsync(User.GetCustomerId(), code, ct);
        if (result is null) ViewBag.NotFound = true;
        return View(result);
    }
}
