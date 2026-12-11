using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Counters;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Loyalty;
using Microsoft.Extensions.Logging;

namespace MektupApp.Application.Customers;

/// <summary>Hesap silinirken taranan kayıtlar (birden çok aggregate; tek kayıt işleminde silinir).</summary>
public interface IAccountEraser
{
    /// <summary>Üyenin tüm mektupları (listeden silinmiş olanlar dahil).</summary>
    Task<IReadOnlyList<Letter>> ListAllLettersAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>
    /// Yorumlar, gönderilmiş bildirimler, onay kodu / şifre sıfırlama talepleri ve bekleyen kayıtları silinmek üzere işaretler
    /// (SaveChanges ile uygulanır).
    /// </summary>
    Task RemovePersonalRecordsAsync(Guid customerId, string email, CancellationToken ct = default);
}

/// <param name="ActiveOrders">Devam eden siparişlerin numaraları; doluysa hesap silinemez.</param>
public sealed record AccountDeletionInfoDto(bool HasPassword, bool IsAdmin, IReadOnlyList<string> ActiveOrders, decimal PointsBalance)
{
    public bool CanDelete => !IsAdmin && ActiveOrders.Count == 0;
}

/// <summary>
/// Üyenin hesabını silmesi. Kişisel bilgiler, mektup metinleri, fotoğraf / belgeler, özlem sayacı, yorumlar ve bildirimler silinir;
/// sipariş ve ödeme kayıtları (alıcı / gönderen adresi ve tutarlar) yasal saklama için kalır. Geri alınamaz.
/// </summary>
public sealed class AccountDeletionService(
    ICustomerRepository customers,
    IAccountEraser eraser,
    ILoyaltyAccountRepository loyaltyAccounts,
    ILoveCounterRepository counters,
    IPasswordHasher hasher,
    IFileStorage files,
    IEmailSender email,
    NotificationTemplates templates,
    IUnitOfWork unitOfWork,
    ILogger<AccountDeletionService> logger,
    DeletedAccountFingerprints fingerprints)
{
    /// <summary>Şifresi olmayan (Google) hesaplarda onay için yazılan kelime.</summary>
    public const string ConfirmWord = "SİL";

    public async Task<AccountDeletionInfoDto> GetInfoAsync(Guid customerId, CancellationToken ct = default)
    {
        var customer = await LoadAsync(customerId, ct);
        var account = await loyaltyAccounts.GetByCustomerAsync(customerId, ct);
        return new AccountDeletionInfoDto(customer.HasPassword, customer.IsAdmin,
            ActiveOrders(await eraser.ListAllLettersAsync(customerId, ct)), account?.Balance ?? 0);
    }

    /// <param name="password">Şifreli hesaplarda mevcut şifre.</param>
    /// <param name="confirmWord">Şifresiz (Google) hesaplarda <see cref="ConfirmWord"/>.</param>
    public async Task DeleteAsync(Guid customerId, string? password, string? confirmWord, CancellationToken ct = default)
    {
        var customer = await LoadAsync(customerId, ct);
        if (customer.IsAdmin) throw new AppException("Yönetici hesabı silinemez. Önce yönetici yetkisi kaldırılmalıdır.");
        if (customer.HasPassword)
        {
            if (string.IsNullOrEmpty(password) || !hasher.Verify(customer.PasswordHash, password))
                throw new AppException("Şifreniz hatalı.");
        }
        else if (!IsConfirmWord(confirmWord))
            throw new AppException($"Onaylamak için {ConfirmWord} yazın.");

        await EraseAsync(customer, notify: true,
            active => $"Devam eden siparişiniz var ({active}). Siparişiniz postaya verildikten sonra veya iptal ederek hesabınızı silebilirsiniz.", ct);
    }

    /// <summary>
    /// Yönetici bir üyeyi siler (Yönetim → Müşteriler): üyenin kendi silmesiyle aynı temizlik yapılır, sipariş ve ödeme
    /// kayıtları kalır. Engellenmiş ya da üyeliği onaylanmamış hesaplar da silinebilir; üyeye e-posta gönderilmez.
    /// </summary>
    public async Task DeleteByAdminAsync(Guid customerId, Guid actingAdminId, CancellationToken ct = default)
    {
        if (customerId == actingAdminId) throw new AppException("Kendi hesabınızı buradan silemezsiniz.");
        var customer = await customers.GetAsync(customerId, ct) ?? throw new AppException("Müşteri bulunamadı.");
        if (customer.IsDeleted) throw new AppException("Bu hesap zaten silinmiş.");
        if (customer.IsAdmin) throw new AppException("Yönetici hesabı silinemez. Önce yönetici yetkisini kaldırın.");
        await EraseAsync(customer, notify: false,
            active => $"Üyenin devam eden siparişi var ({active}). Sipariş postaya verildikten ya da iptal edildikten sonra silinebilir.", ct);
        logger.LogInformation("Yönetici üye hesabını sildi: {CustomerId} (yönetici {AdminId})", customerId, actingAdminId);
    }

    private async Task EraseAsync(Customer customer, bool notify, Func<string, string> activeOrdersMessage, CancellationToken ct)
    {
        var customerId = customer.Id;
        var letters = await eraser.ListAllLettersAsync(customerId, ct);
        var active = ActiveOrders(letters);
        if (active.Count > 0)
            throw new AppException(activeOrdersMessage(string.Join(", ", active)));

        var name = customer.FullName;
        var address = customer.Email.Value;
        var fileKeys = letters.SelectMany(l => l.EraseForDeletedAccount()).ToList();

        if (await loyaltyAccounts.GetByCustomerAsync(customerId, ct) is { Balance: > 0 } account)
            account.Adjust(-account.Balance, "Hesap silindi.");
        await eraser.RemovePersonalRecordsAsync(customerId, address, ct);
        if (await counters.GetByCustomerAsync(customerId, ct) is { } counter)
        {
            if (counter.ImageKey is not null) fileKeys.Add(counter.ImageKey);
            counters.Remove(counter);
        }

        var now = DateTime.UtcNow;
        // Kişisel bilgiler silinmeden önce geri döndürülemez özetleri saklanır (yeniden üyelikte kampanya kötüye kullanımına karşı).
        fingerprints.Remember(customer, now);
        customer.DeleteAccount(now);
        while (await customers.ReferralCodeExistsAsync(customer.ReferralCode, ct)) customer.RegenerateReferralCode();
        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Hesap silindi: {CustomerId}", customerId);

        // Kayıt silindikten sonra: dosya veya bilgilendirme hatası silme işlemini geri çevirmez.
        foreach (var key in fileKeys)
        {
            try { await files.DeleteAsync(key, CancellationToken.None); }
            catch (Exception ex) { logger.LogWarning(ex, "Silinen hesabın dosyası silinemedi: {Key}", key); }
        }
        if (!notify) return;
        try
        {
            var content = templates.AccountDeleted(name);
            await email.SendAsync(address, content.EmailSubject, content.EmailText, content.EmailHtml, CancellationToken.None);
        }
        catch (Exception ex) { logger.LogWarning(ex, "Hesap silme bilgilendirmesi gönderilemedi."); }
    }

    private async Task<Customer> LoadAsync(Guid customerId, CancellationToken ct) =>
        await customers.GetAsync(customerId, ct) is { IsActive: true } c ? c : throw new AppException("Üyelik bulunamadı.");

    private static List<string> ActiveOrders(IEnumerable<Letter> letters) =>
        letters.Where(l => l.HasActiveOrder).Select(l => l.OrderNo).ToList();

    private static bool IsConfirmWord(string? word) =>
        (word ?? "").Trim().Replace('ı', 'i').Replace('İ', 'i').ToLowerInvariant() == "sil";
}
