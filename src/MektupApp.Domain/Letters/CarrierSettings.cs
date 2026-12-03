using MektupApp.Domain.Common;

namespace MektupApp.Domain.Letters;

/// <summary>
/// Taşıyıcı (PTT) entegrasyonu ayarı (sistemde tek kayıt). Kapalıyken gönderi kaydı açılmaz, barkod alınmaz,
/// hareketler PTT'den çekilmez; takip numarası ve hareketler yönetimdeki "Kargo Takibi" ekranından elle girilir.
/// </summary>
public sealed class CarrierSettings : AggregateRoot
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000007");

    private CarrierSettings() { } // EF Core

    public bool IntegrationEnabled { get; private set; } = true;
    public DateTime UpdatedAt { get; private set; }
    public string? UpdatedBy { get; private set; }

    public static CarrierSettings CreateDefault() =>
        new() { Id = SingletonId, IntegrationEnabled = true, UpdatedAt = DateTime.UtcNow, UpdatedBy = "sistem" };

    public void SetIntegrationEnabled(bool enabled, string updatedBy)
    {
        IntegrationEnabled = enabled;
        UpdatedBy = Guard.Required(updatedBy, "Güncelleyen", 200);
        UpdatedAt = DateTime.UtcNow;
    }
}

public interface ICarrierSettingsRepository
{
    Task<CarrierSettings?> GetAsync(CancellationToken ct = default);
    void Add(CarrierSettings settings);
}
