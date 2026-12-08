using System.Security.Cryptography;
using System.Text;
using MektupApp.Application.Abstractions;
using MektupApp.Domain.Customers;
using Microsoft.Extensions.Logging;

namespace MektupApp.Application.Customers;

public sealed class AccountDeletionOptions
{
    public const string Section = "AccountDeletion";

    /// <summary>
    /// Parmak izi özetlerinin gizli anahtarı. Sunucuda uzun, rastgele bir değer verilmeli; sonradan değiştirilirse
    /// eski kayıtlar artık eşleşmez. Boşsa yerleşik değer kullanılır.
    /// </summary>
    public string FingerprintKey { get; init; } = string.Empty;

    /// <summary>Silinen hesabın parmak izi kaç gün saklanır (sonra otomatik silinir).</summary>
    public int FingerprintRetentionDays { get; init; } = 730;
}

/// <summary>
/// Silinen hesapların e-posta / telefon / Google kimliğinin geri döndürülemez özetleri. Aynı bilgilerle yeniden üye olan
/// kişi eski hesabına bağlanır: yeni üye kampanyaları ve kişi başı kampanya hakları hesap silinip açılarak yenilenemez.
/// </summary>
public sealed class DeletedAccountFingerprints(
    IDeletedAccountFingerprintRepository fingerprints,
    AccountDeletionOptions options)
{
    private const string BuiltInKey = "mektupapp:deleted-account-fingerprint:v1";

    public IReadOnlyList<(FingerprintKind Kind, string Hash)> Compute(string? email, string? phone, string? googleSubject)
    {
        var list = new List<(FingerprintKind, string)>();
        if (!string.IsNullOrWhiteSpace(email)) list.Add((FingerprintKind.Email, Hash(FingerprintKind.Email, DeletedAccountFingerprint.NormalizeEmail(email))));
        if (!string.IsNullOrWhiteSpace(phone)) list.Add((FingerprintKind.Phone, Hash(FingerprintKind.Phone, phone.Trim())));
        if (!string.IsNullOrWhiteSpace(googleSubject)) list.Add((FingerprintKind.Google, Hash(FingerprintKind.Google, googleSubject.Trim())));
        return list;
    }

    public IReadOnlyList<(FingerprintKind Kind, string Hash)> Compute(Customer customer) =>
        Compute(customer.Email.Value, customer.Phone.Value, customer.GoogleSubject);

    /// <summary>Silinmeden önce, hesabın parmak izlerini ekler (SaveChanges çağıranındır).</summary>
    public void Remember(Customer customer, DateTime now)
    {
        var retention = TimeSpan.FromDays(Math.Max(1, options.FingerprintRetentionDays));
        foreach (var (kind, hash) in Compute(customer))
            fingerprints.Add(DeletedAccountFingerprint.Create(kind, hash, customer.Id, now, retention));
    }

    /// <summary>Bu kişinin süresi dolmamış, silinmiş hesaplarının kimlikleri (önce silinen önce; sonuncusu en son silinen).</summary>
    public async Task<IReadOnlyList<Guid>> FindDeletedAccountsAsync(Customer customer, DateTime now, CancellationToken ct = default)
    {
        var hashes = Compute(customer).Select(x => x.Hash).ToList();
        var matches = await fingerprints.FindAsync(hashes, now, ct);
        return matches
            .Where(m => m.DeletedCustomerId != customer.Id)
            .OrderBy(m => m.CreatedAt)
            .Select(m => m.DeletedCustomerId)
            .Distinct()
            .ToList();
    }

    public Task<int> PurgeExpiredAsync(DateTime now, CancellationToken ct = default) => fingerprints.PurgeExpiredAsync(now, ct);

    private string Hash(FingerprintKind kind, string value)
    {
        var key = Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(options.FingerprintKey) ? BuiltInKey : options.FingerprintKey);
        var data = Encoding.UTF8.GetBytes($"{(int)kind}:{value}");
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, data));
    }
}

/// <summary>
/// Üyelik tamamlandığında: e-posta, telefon ya da Google hesabı daha önce silinmiş bir hesapla eşleşiyorsa yeni hesap ona bağlanır.
/// Üyeye bir şey gösterilmez; yalnızca kampanya ve davet hesapları buna göre yapılır.
/// </summary>
public sealed class ReturningMemberHandler(
    ICustomerRepository customers,
    DeletedAccountFingerprints fingerprints,
    IUnitOfWork unitOfWork,
    ILogger<ReturningMemberHandler> logger) : IDomainEventHandler<CustomerRegistered>
{
    public async Task HandleAsync(CustomerRegistered domainEvent, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var customer = await customers.GetAsync(domainEvent.CustomerId, ct);
        if (customer is null || customer.IsDeleted) return;

        // En son silinen hesap en sona: bağ ona kurulur (onun da önceki hesabı varsa zincir oradan sürer),
        // üyelik günü hepsinin en eskisi olur.
        var linked = false;
        foreach (var previousId in await fingerprints.FindDeletedAccountsAsync(customer, now, ct))
        {
            if (await customers.GetAsync(previousId, ct) is not { IsDeleted: true } previous) continue;
            customer.LinkToDeletedAccount(previous);
            linked = true;
        }
        if (linked)
        {
            await unitOfWork.SaveChangesAsync(ct);
            logger.LogInformation("Yeni üyelik daha önce silinmiş bir hesapla eşleşti: {CustomerId} → {PreviousId}",
                customer.Id, customer.PreviousCustomerId);
        }

        try { await fingerprints.PurgeExpiredAsync(now, ct); }
        catch (Exception ex) { logger.LogWarning(ex, "Süresi dolan hesap parmak izleri silinemedi."); }
    }
}
