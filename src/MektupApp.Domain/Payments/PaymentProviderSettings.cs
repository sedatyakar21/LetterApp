using MektupApp.Domain.Common;

namespace MektupApp.Domain.Payments;

/// <summary>
/// Kart ödemesinde kullanılan sanal POS / ödeme sağlayıcısı (sistemde tek kayıt; yönetim panelinden seçilir).
/// Seçim yalnızca yeni ödemeleri etkiler: başlamış ödemeler ve iadeler, ödemeyi alan sağlayıcıyla yürür.
/// Kayıt yoksa appsettings → Payment:Provider kullanılır.
/// </summary>
public sealed class PaymentProviderSettings : AggregateRoot
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000006");
    public const int MaxKeyLength = 30;

    private PaymentProviderSettings() { } // EF Core

    /// <summary>Sağlayıcı anahtarı: "Iyzico", "Garanti", "PayTR", "PttAkilliEsnaf" ya da "Simulation".</summary>
    public string ActiveProvider { get; private set; } = string.Empty;
    public DateTime UpdatedAt { get; private set; }
    public string? UpdatedBy { get; private set; }

    public static PaymentProviderSettings Create(string activeProvider, string updatedBy)
    {
        var s = new PaymentProviderSettings { Id = SingletonId };
        s.Select(activeProvider, updatedBy);
        return s;
    }

    public void Select(string activeProvider, string updatedBy)
    {
        ActiveProvider = Guard.Required(activeProvider, "Ödeme sağlayıcısı", MaxKeyLength);
        UpdatedBy = Guard.Required(updatedBy, "Güncelleyen", 200);
        UpdatedAt = DateTime.UtcNow;
    }
}

public interface IPaymentProviderSettingsRepository
{
    Task<PaymentProviderSettings?> GetAsync(CancellationToken ct = default);
    void Add(PaymentProviderSettings settings);
}
