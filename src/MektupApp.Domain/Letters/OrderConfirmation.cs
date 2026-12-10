using MektupApp.Domain.Common;

namespace MektupApp.Domain.Letters;

/// <summary>
/// Sipariş onayı: müşteri "Kontrol" adımından ödemeye geçerken işaretlemesi gereken bir madde
/// (ör. "Alıcının adresini eksiksiz yazdığımı onaylıyorum."). Yönetim panelinden girilir.
/// <see cref="Audience"/> boşsa her siparişte, doluysa yalnızca o alıcı türündeki (Asker / Cezaevi ...) siparişlerde sorulur.
/// Onaylanan metinler mektupta anlık kopya olarak saklanır; madde sonradan değişse ya da silinse de kayıt bozulmaz.
/// </summary>
public sealed class OrderConfirmation : AggregateRoot
{
    public const int TextMax = 500;

    // Başlangıç maddeleri (OrderConfirmations migration'ı bu kimliklerle ekler).
    public static readonly Guid SeedAddressId = new("0c0f1a00-0000-0000-0000-000000000001");
    public static readonly Guid SeedReviewedId = new("0c0f1a00-0000-0000-0000-000000000002");
    public static readonly Guid SeedPersonalizedId = new("0c0f1a00-0000-0000-0000-000000000003");
    public static readonly Guid SeedDeliveryId = new("0c0f1a00-0000-0000-0000-000000000004");
    public static readonly Guid SeedSoldierUnitId = new("0c0f1a00-0000-0000-0000-000000000005");
    public static readonly Guid SeedSoldierReturnId = new("0c0f1a00-0000-0000-0000-000000000006");
    public static readonly Guid SeedInmateNameId = new("0c0f1a00-0000-0000-0000-000000000007");
    public static readonly Guid SeedInmateReviewId = new("0c0f1a00-0000-0000-0000-000000000008");

    private OrderConfirmation() { } // EF Core

    public string Text { get; private set; } = string.Empty;
    /// <summary>Hangi alıcı türünde sorulur; null: tüm siparişlerde (ortak madde).</summary>
    public RecipientType? Audience { get; private set; }
    /// <summary>Pasif madde müşteriye sorulmaz.</summary>
    public bool IsActive { get; private set; }
    /// <summary>Küçük sayı önce gösterilir.</summary>
    public int SortOrder { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static OrderConfirmation Create(string text, RecipientType? audience, int sortOrder = 0, bool isActive = true)
    {
        var c = new OrderConfirmation { CreatedAt = DateTime.UtcNow };
        c.Update(text, audience, sortOrder, isActive);
        return c;
    }

    public void Update(string text, RecipientType? audience, int sortOrder, bool isActive)
    {
        Text = Guard.Required(text, "Onay metni", TextMax);
        if (audience is { } a && !Enum.IsDefined(a)) throw new DomainException("Geçersiz alıcı türü.");
        if (sortOrder is < 0 or > 9999) throw new DomainException("Sıra 0 ile 9999 arasında olmalıdır.");
        Audience = audience;
        SortOrder = sortOrder;
        IsActive = isActive;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Bu alıcı türündeki siparişte sorulur mu.</summary>
    public bool AppliesTo(RecipientType recipientType) => Audience is null || Audience == recipientType;
}

public interface IOrderConfirmationRepository
{
    Task<OrderConfirmation?> GetAsync(Guid id, CancellationToken ct = default);
    /// <summary>Önce ortak maddeler, sonra sıraya göre.</summary>
    Task<IReadOnlyList<OrderConfirmation>> ListAsync(bool activeOnly, CancellationToken ct = default);
    void Add(OrderConfirmation confirmation);
    void Remove(OrderConfirmation confirmation);
}
