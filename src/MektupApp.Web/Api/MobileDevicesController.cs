using MektupApp.Application.Notifications;
using MektupApp.Domain.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Api;

/// <param name="Token">Firebase Cloud Messaging cihaz kimliği.</param>
/// <param name="Platform">"Android" / "Ios".</param>
/// <param name="AppVersion">Uygulama sürümü (ör. 1.2.0+12); isteğe bağlı.</param>
public sealed record DeviceRegisterRequest(string? Token, PushPlatform Platform, string? AppVersion);

public sealed record DeviceUnregisterRequest(string? Token);

/// <summary>
/// Anlık bildirim cihaz kaydı. Uygulama girişten sonra (ve kimlik yenilendiğinde) kaydeder, çıkış yapmadan önce siler.
/// </summary>
[Route("api/mobile/devices")]
public sealed class MobileDevicesController(PushDeviceService devices) : MobileApiController
{
    [HttpPost]
    public async Task<IActionResult> Register(DeviceRegisterRequest req, CancellationToken ct)
    {
        await devices.RegisterAsync(CustomerId, req.Token, req.Platform, req.AppVersion, ct);
        return NoContent();
    }

    /// <summary>Çıkışta. Kimlik bu üyeye ait değilse ya da kayıtlı değilse bir şey yapılmaz.</summary>
    [HttpPost("unregister")]
    public async Task<IActionResult> Unregister(DeviceUnregisterRequest req, CancellationToken ct)
    {
        await devices.UnregisterAsync(CustomerId, req.Token, ct);
        return NoContent();
    }
}
