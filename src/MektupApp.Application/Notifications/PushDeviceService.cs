using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

/// <summary>
/// Mobil uygulamanın anlık bildirim cihaz kaydı: girişte / açılışta Firebase kimliği bildirilir, çıkışta silinir.
/// </summary>
public sealed class PushDeviceService(IPushDeviceRepository devices, IUnitOfWork unitOfWork)
{
    /// <summary>
    /// Cihazı üyeye kaydeder. Aynı kimlik zaten kayıtlıysa güncellenir; başka üyeye aitse (aynı telefonda başka hesapla
    /// giriş) bu üyeye geçer, böylece önceki üyenin bildirimleri bu telefona gitmez.
    /// </summary>
    public async Task RegisterAsync(Guid customerId, string? token, PushPlatform platform, string? appVersion, CancellationToken ct = default)
    {
        var value = Normalize(token);
        try
        {
            if (await devices.GetByTokenAsync(value, ct) is { } existing)
                existing.Refresh(customerId, platform, appVersion);
            else
                devices.Add(PushDevice.Register(customerId, value, platform, appVersion));
        }
        catch (DomainException ex) { throw new AppException(ex.Message); }
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Çıkışta: kimlik bu üyeye aitse silinir (başkasınınkine dokunulmaz). Kayıt yoksa sessizce geçer.</summary>
    public async Task UnregisterAsync(Guid customerId, string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return;
        if (await devices.GetByTokenAsync(token.Trim(), ct) is { } device && device.CustomerId == customerId)
        {
            devices.Remove(device);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    private static string Normalize(string? token)
    {
        var value = token?.Trim() ?? "";
        if (value.Length == 0) throw new AppException("Cihaz kimliği boş olamaz.");
        if (value.Length > PushDevice.TokenMax) throw new AppException("Cihaz kimliği çok uzun.");
        return value;
    }
}
