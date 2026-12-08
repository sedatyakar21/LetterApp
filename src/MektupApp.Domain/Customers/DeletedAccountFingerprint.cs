using MektupApp.Domain.Common;

namespace MektupApp.Domain.Customers;

public enum FingerprintKind
{
    Email = 1,
    Phone = 2,
    Google = 3
}

/// <summary>
/// Silinen hesabın geri döndürülemez parmak izi: e-posta, telefon ya da Google kimliğinin anahtarlı özeti (HMAC-SHA256).
/// Kişisel bilginin kendisi saklanmaz. Aynı bilgilerle yeniden üye olan kişi eski hesabına bağlanır; böylece yeni üye
/// kampanyaları, kişi başı kampanya hakları ve davet puanı hesap silip yeniden açarak tekrar kullanılamaz.
/// Süresi dolan kayıt eşleşmede kullanılmaz ve temizlenir.
/// </summary>
public sealed class DeletedAccountFingerprint : Entity
{
    public const int HashLength = 64; // hex SHA-256

    private DeletedAccountFingerprint() { } // EF Core

    public FingerprintKind Kind { get; private set; }
    public string Hash { get; private set; } = string.Empty;
    /// <summary>Silinen (adsızlaştırılmış) hesabın kimliği.</summary>
    public Guid DeletedCustomerId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }

    public static DeletedAccountFingerprint Create(FingerprintKind kind, string hash, Guid deletedCustomerId, DateTime now, TimeSpan retention)
    {
        if (!Enum.IsDefined(kind)) throw new DomainException("Geçersiz parmak izi türü.");
        if (hash is not { Length: HashLength } || !hash.All(Uri.IsHexDigit)) throw new DomainException("Geçersiz parmak izi.");
        if (retention <= TimeSpan.Zero) throw new DomainException("Saklama süresi geçersiz.");
        return new DeletedAccountFingerprint
        {
            Kind = kind, Hash = hash.ToLowerInvariant(), DeletedCustomerId = deletedCustomerId, CreatedAt = now, ExpiresAt = now + retention
        };
    }

    /// <summary>
    /// Karşılaştırma için e-posta: küçük harf, "+etiket" atılır; Gmail'de noktalar da önemsizdir
    /// ("Ali.Veli+indirim@googlemail.com" → "aliveli@gmail.com").
    /// </summary>
    public static string NormalizeEmail(string email)
    {
        var value = (email ?? string.Empty).Trim().ToLowerInvariant();
        var at = value.LastIndexOf('@');
        if (at <= 0) return value;
        var local = value[..at];
        var domain = value[(at + 1)..];
        var plus = local.IndexOf('+');
        if (plus > 0) local = local[..plus];
        if (domain is "gmail.com" or "googlemail.com")
        {
            local = local.Replace(".", "");
            domain = "gmail.com";
        }
        return $"{local}@{domain}";
    }
}

public interface IDeletedAccountFingerprintRepository
{
    /// <summary>Süresi dolmamış, verilen özetlerden biriyle eşleşen kayıtlar.</summary>
    Task<IReadOnlyList<DeletedAccountFingerprint>> FindAsync(IReadOnlyCollection<string> hashes, DateTime now, CancellationToken ct = default);
    void Add(DeletedAccountFingerprint fingerprint);
    /// <summary>Süresi dolan kayıtları siler (SaveChanges gerekmez).</summary>
    Task<int> PurgeExpiredAsync(DateTime now, CancellationToken ct = default);
}
