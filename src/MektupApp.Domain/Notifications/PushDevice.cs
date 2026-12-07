using System.ComponentModel.DataAnnotations;
using MektupApp.Domain.Common;

namespace MektupApp.Domain.Notifications;

public enum PushPlatform
{
    [Display(Name = "Android")] Android = 0,
    [Display(Name = "iOS")] Ios = 1
}

/// <summary>
/// Anlık bildirim alacak cihaz: mobil uygulama girişte Firebase'den aldığı cihaz kimliğini (FCM token) kaydeder,
/// çıkışta siler. Aynı cihazda başka üye giriş yaparsa kayıt o üyeye geçer (bir kimlik tek üyeye aittir).
/// Firebase kimliğin artık geçersiz olduğunu bildirirse kayıt silinir.
/// </summary>
public sealed class PushDevice : AggregateRoot
{
    public const int TokenMax = 500;
    public const int AppVersionMax = 30;

    private PushDevice() { } // EF Core

    public Guid CustomerId { get; private set; }
    public string Token { get; private set; } = string.Empty;
    public PushPlatform Platform { get; private set; }
    public string? AppVersion { get; private set; }
    public DateTime CreatedAt { get; private set; }
    /// <summary>Uygulamanın kimliği en son bildirdiği an (her girişte / açılışta güncellenir).</summary>
    public DateTime LastSeenAt { get; private set; }

    public static PushDevice Register(Guid customerId, string token, PushPlatform platform, string? appVersion)
    {
        var now = DateTime.UtcNow;
        return new PushDevice
        {
            CustomerId = customerId,
            Token = Guard.Required(token, "Cihaz kimliği", TokenMax),
            Platform = platform,
            AppVersion = Guard.Optional(appVersion, "Uygulama sürümü", AppVersionMax),
            CreatedAt = now,
            LastSeenAt = now
        };
    }

    /// <summary>Uygulama kimliği yeniden bildirdi: sahibi (başka üye giriş yaptıysa), platform ve sürüm güncellenir.</summary>
    public void Refresh(Guid customerId, PushPlatform platform, string? appVersion)
    {
        CustomerId = customerId;
        Platform = platform;
        AppVersion = Guard.Optional(appVersion, "Uygulama sürümü", AppVersionMax);
        LastSeenAt = DateTime.UtcNow;
    }
}

public interface IPushDeviceRepository
{
    Task<PushDevice?> GetByTokenAsync(string token, CancellationToken ct = default);
    Task<IReadOnlyList<PushDevice>> ListByCustomerAsync(Guid customerId, CancellationToken ct = default);
    Task<int> CountAsync(CancellationToken ct = default);
    /// <summary>Etkin (engellenmemiş) üyelerin cihazları. <paramref name="customerIds"/> null ise tüm üyeler.</summary>
    Task<IReadOnlyList<PushDevice>> ListForActiveCustomersAsync(IReadOnlyCollection<Guid>? customerIds, CancellationToken ct = default);
    /// <summary>Anlık bildirim alabilen etkin üye ve cihaz sayısı.</summary>
    Task<(int Customers, int Devices)> CountActiveAsync(CancellationToken ct = default);
    void Add(PushDevice device);
    void Remove(PushDevice device);
}
