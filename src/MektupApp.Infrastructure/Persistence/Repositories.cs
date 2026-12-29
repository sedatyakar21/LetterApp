using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Loyalty;
using Microsoft.EntityFrameworkCore;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class LetterRepository(AppDbContext db) : ILetterRepository
{
    public Task<Letter?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.Letters.FirstOrDefaultAsync(l => l.Id == id, ct);

    public Task<Letter?> GetByTrackingCodeAsync(string trackingCode, CancellationToken ct = default) =>
        db.Letters.FirstOrDefaultAsync(l => l.TrackingCode == trackingCode, ct);

    public async Task<IReadOnlyList<Letter>> ListByCustomerAsync(Guid customerId, CancellationToken ct = default)
    {
        return await db.Letters
            .Where(l => l.CustomerId == customerId && !l.IsDeleted)
            .OrderByDescending(l => l.UpdatedAt)
            .AsSplitQuery()
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Letter>> ListByStatusAsync(IEnumerable<LetterStatus> statuses, CancellationToken ct = default)
    {
        var set = statuses.ToList();
        return await db.Letters
            .Where(l => set.Contains(l.Status))
            .OrderBy(l => l.UpdatedAt)
            .AsSplitQuery()
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Letter>> ListForCarrierSyncAsync(string carrier, DateTime checkedBefore, int maxCount, CancellationToken ct = default) =>
        await db.Letters
            .Where(l => l.Status == LetterStatus.Shipped && l.Carrier == carrier &&
                        (l.CarrierCheckedAt == null || l.CarrierCheckedAt < checkedBefore))
            .OrderBy(l => l.CarrierCheckedAt ?? DateTime.MinValue)
            .Take(maxCount)
            .ToListAsync(ct);

    public Task<bool> OrderNoExistsAsync(string orderNo, CancellationToken ct = default) =>
        db.Letters.IgnoreQueryFilters().AnyAsync(l => l.OrderNo == orderNo, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetOrderNumbersAsync(IReadOnlyCollection<Guid> letterIds, CancellationToken ct = default)
    {
        if (letterIds.Count == 0) return new Dictionary<Guid, string>();
        var ids = letterIds.Distinct().ToList();
        return await db.Letters.IgnoreQueryFilters().AsNoTracking()
            .Where(l => ids.Contains(l.Id))
            .Select(l => new { l.Id, l.OrderNo })
            .ToDictionaryAsync(x => x.Id, x => x.OrderNo, ct);
    }

    public void Add(Letter letter) => db.Letters.Add(letter);
}

internal sealed class CarrierSettingsRepository(AppDbContext db) : ICarrierSettingsRepository
{
    public Task<CarrierSettings?> GetAsync(CancellationToken ct = default) =>
        db.Set<CarrierSettings>().FirstOrDefaultAsync(s => s.Id == CarrierSettings.SingletonId, ct);

    public void Add(CarrierSettings settings) => db.Set<CarrierSettings>().Add(settings);
}

internal sealed class WeightSettingsRepository(AppDbContext db) : IWeightSettingsRepository
{
    public Task<WeightSettings?> GetAsync(CancellationToken ct = default) =>
        db.Set<WeightSettings>().FirstOrDefaultAsync(s => s.Id == WeightSettings.SingletonId, ct);

    public void Add(WeightSettings settings) => db.Set<WeightSettings>().Add(settings);
}

internal sealed class LetterColorRepository(AppDbContext db) : ILetterColorRepository
{
    private DbSet<LetterColorOption> Set => db.Set<LetterColorOption>();

    public Task<LetterColorOption?> GetAsync(Guid id, CancellationToken ct = default) => Set.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<LetterColorOption>> ListAllAsync(CancellationToken ct = default) =>
        await Set.OrderBy(c => c.Kind).ThenBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);

    // SQL Server varsayılan harmanlaması büyük/küçük harf duyarsızdır.
    public Task<bool> NameExistsAsync(LetterColorKind kind, string name, Guid? exceptId, CancellationToken ct = default) =>
        Set.AnyAsync(c => c.Kind == kind && !c.IsDeleted && c.Name == name && c.Id != exceptId, ct);

    public void Add(LetterColorOption color) => Set.Add(color);
}

internal sealed class OrderConfirmationRepository(AppDbContext db) : IOrderConfirmationRepository
{
    private DbSet<OrderConfirmation> Set => db.Set<OrderConfirmation>();

    public Task<OrderConfirmation?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<OrderConfirmation>> ListAsync(bool activeOnly, CancellationToken ct = default) =>
        await Set.Where(c => !activeOnly || c.IsActive)
            .OrderBy(c => c.Audience == null ? 0 : 1).ThenBy(c => c.SortOrder).ThenBy(c => c.CreatedAt)
            .ToListAsync(ct);

    public void Add(OrderConfirmation confirmation) => Set.Add(confirmation);
    public void Remove(OrderConfirmation confirmation) => Set.Remove(confirmation);
}

internal sealed class ContactMessageRepository(AppDbContext db) : MektupApp.Domain.Support.IContactMessageRepository
{
    private DbSet<MektupApp.Domain.Support.ContactMessage> Set => db.Set<MektupApp.Domain.Support.ContactMessage>();

    public Task<MektupApp.Domain.Support.ContactMessage?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<MektupApp.Domain.Support.ContactMessage>> ListAsync(bool openOnly, CancellationToken ct = default) =>
        await Set.Where(m => !openOnly || m.ResolvedAt == null).OrderByDescending(m => m.CreatedAt).Take(500).ToListAsync(ct);

    public Task<int> CountOpenAsync(CancellationToken ct = default) => Set.CountAsync(m => m.ResolvedAt == null, ct);

    public void Add(MektupApp.Domain.Support.ContactMessage message) => Set.Add(message);
    public void Remove(MektupApp.Domain.Support.ContactMessage message) => Set.Remove(message);
}

internal sealed class ScentRepository(AppDbContext db) : MektupApp.Domain.Scents.IScentRepository
{
    private DbSet<MektupApp.Domain.Scents.ScentOption> Set => db.Set<MektupApp.Domain.Scents.ScentOption>();

    public Task<MektupApp.Domain.Scents.ScentOption?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<MektupApp.Domain.Scents.ScentOption>> ListAsync(bool activeOnly, CancellationToken ct = default) =>
        await Set.Where(s => !activeOnly || s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(ct);

    public Task<bool> IsUsedAsync(Guid id, CancellationToken ct = default) =>
        db.Letters.AnyAsync(l => !l.IsDeleted && l.Scent != null && l.Scent.ScentId == id, ct);

    // SQL Server varsayılan harmanlaması büyük/küçük harf duyarsızdır.
    public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct = default) =>
        Set.AnyAsync(s => s.Name == name && s.Id != exceptId, ct);

    public void Add(MektupApp.Domain.Scents.ScentOption scent) => Set.Add(scent);
    public void Remove(MektupApp.Domain.Scents.ScentOption scent) => Set.Remove(scent);
}

internal sealed class AcquisitionChannelRepository(AppDbContext db) : IAcquisitionChannelRepository
{
    private DbSet<AcquisitionChannelOption> Set => db.Set<AcquisitionChannelOption>();

    public async Task<IReadOnlyList<AcquisitionChannelOption>> ListAsync(bool activeOnly, CancellationToken ct = default) =>
        await Set.Where(o => !activeOnly || o.IsActive).OrderBy(o => o.SortOrder).ThenBy(o => o.Name).ToListAsync(ct);

    public Task<AcquisitionChannelOption?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(o => o.Id == id, ct);

    public Task<AcquisitionChannelOption?> GetByKeyAsync(string key, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(o => o.Key == key, ct);

    public async Task<bool> IsUsedAsync(string key, CancellationToken ct = default) =>
        await db.Customers.AnyAsync(c => c.AcquisitionChannel == key, ct)
        || await db.Set<PendingRegistration>().AnyAsync(p => p.Channel == key, ct);

    // SQL Server varsayılan harmanlaması büyük/küçük harf duyarsızdır.
    public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct = default) =>
        Set.AnyAsync(o => o.Name == name && o.Id != exceptId, ct);

    public void Add(AcquisitionChannelOption option) => Set.Add(option);
    public void Remove(AcquisitionChannelOption option) => Set.Remove(option);
}

internal sealed class ExpenseRepository(AppDbContext db) : MektupApp.Domain.Expenses.IExpenseRepository
{
    private DbSet<MektupApp.Domain.Expenses.Expense> Set => db.Set<MektupApp.Domain.Expenses.Expense>();

    public Task<MektupApp.Domain.Expenses.Expense?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task<IReadOnlyList<MektupApp.Domain.Expenses.Expense>> ListAsync(DateOnly from, DateOnly to, Guid? categoryId,
        CancellationToken ct = default) =>
        await Set.Where(e => e.Date >= from && e.Date <= to && (categoryId == null || e.CategoryId == categoryId))
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ToListAsync(ct);

    public void Add(MektupApp.Domain.Expenses.Expense expense) => Set.Add(expense);
    public void Remove(MektupApp.Domain.Expenses.Expense expense) => Set.Remove(expense);
}

internal sealed class ExpenseCategoryRepository(AppDbContext db) : MektupApp.Domain.Expenses.IExpenseCategoryRepository
{
    private DbSet<MektupApp.Domain.Expenses.ExpenseCategory> Set => db.Set<MektupApp.Domain.Expenses.ExpenseCategory>();

    public Task<MektupApp.Domain.Expenses.ExpenseCategory?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<MektupApp.Domain.Expenses.ExpenseCategory>> ListAsync(CancellationToken ct = default) =>
        await Set.OrderBy(c => c.Name).ToListAsync(ct);

    // SQL Server varsayılan harmanlaması büyük/küçük harf duyarsızdır.
    public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct = default) =>
        Set.AnyAsync(c => c.Name == name && c.Id != exceptId, ct);

    public Task<bool> IsUsedAsync(Guid id, CancellationToken ct = default) =>
        db.Set<MektupApp.Domain.Expenses.Expense>().AnyAsync(e => e.CategoryId == id, ct);

    public void Add(MektupApp.Domain.Expenses.ExpenseCategory category) => Set.Add(category);
    public void Remove(MektupApp.Domain.Expenses.ExpenseCategory category) => Set.Remove(category);
}

internal sealed class PostcardRepository(AppDbContext db) : MektupApp.Domain.Postcards.IPostcardRepository
{
    private DbSet<MektupApp.Domain.Postcards.PostcardDesign> Set => db.Set<MektupApp.Domain.Postcards.PostcardDesign>();

    public Task<MektupApp.Domain.Postcards.PostcardDesign?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<MektupApp.Domain.Postcards.PostcardDesign>> ListAsync(bool activeOnly, CancellationToken ct = default) =>
        await Set.Where(p => !activeOnly || p.IsActive)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Category).ThenBy(p => p.Title)
            .ToListAsync(ct);

    public Task<bool> IsUsedAsync(Guid id, CancellationToken ct = default) =>
        db.Letters.AnyAsync(l => !l.IsDeleted && l.Postcards.Any(p => p.DesignId == id), ct);

    public void Add(MektupApp.Domain.Postcards.PostcardDesign postcard) => Set.Add(postcard);
    public void Remove(MektupApp.Domain.Postcards.PostcardDesign postcard) => Set.Remove(postcard);
}

internal sealed class ContactChangeRepository(AppDbContext db) : IContactChangeRepository
{
    public async Task<IReadOnlyList<ContactChangeRequest>> ListOpenAsync(Guid customerId, DateTime now, CancellationToken ct = default) =>
        await db.Set<ContactChangeRequest>()
            .Where(r => r.CustomerId == customerId && r.ClosedAt == null && r.ExpiresAt > now)
            .ToListAsync(ct);

    public Task<int> CountSinceAsync(Guid customerId, ContactChangeKind kind, DateTime since, CancellationToken ct = default) =>
        db.Set<ContactChangeRequest>().CountAsync(r => r.CustomerId == customerId && r.Kind == kind && r.CreatedAt >= since, ct);

    public void Add(ContactChangeRequest request) => db.Set<ContactChangeRequest>().Add(request);
}

internal sealed class PendingRegistrationRepository(AppDbContext db) : IPendingRegistrationRepository
{
    private DbSet<PendingRegistration> Set => db.Set<PendingRegistration>();

    public Task<PendingRegistration?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<PendingRegistration>> ListByEmailAsync(string email, CancellationToken ct = default) =>
        await Set.Where(r => r.Email == email).ToListAsync(ct);

    public Task<int> CountSmsSinceAsync(string phone, DateTime since, CancellationToken ct = default) =>
        Set.CountAsync(r => r.Phone == phone && r.CodeMethod != PasswordResetMethod.Email && r.CreatedAt >= since, ct);

    public Task PurgeAsync(DateTime before, CancellationToken ct = default) =>
        Set.Where(r => r.CreatedAt < before).ExecuteDeleteAsync(ct);

    public void Add(PendingRegistration registration) => Set.Add(registration);
    public void Remove(PendingRegistration registration) => Set.Remove(registration);
}

internal sealed class PasswordResetRepository(AppDbContext db) : IPasswordResetRepository
{
    // Varsayılan ayar aynı istekte eklenmiş ama henüz kaydedilmemiş olabilir: önce bellekteki kayda bakılır.
    public async Task<PasswordResetSettings?> GetSettingsAsync(CancellationToken ct = default) =>
        db.Set<PasswordResetSettings>().Local.FirstOrDefault(s => s.Id == PasswordResetSettings.SingletonId)
        ?? await db.Set<PasswordResetSettings>().FirstOrDefaultAsync(s => s.Id == PasswordResetSettings.SingletonId, ct);

    public void AddSettings(PasswordResetSettings settings) => db.Set<PasswordResetSettings>().Add(settings);

    public Task<PasswordResetRequest?> GetBySecretHashAsync(string secretHash, CancellationToken ct = default) =>
        db.Set<PasswordResetRequest>().FirstOrDefaultAsync(r => r.SecretHash == secretHash, ct);

    public async Task<IReadOnlyList<PasswordResetRequest>> ListOpenAsync(Guid customerId, DateTime now, CancellationToken ct = default) =>
        await db.Set<PasswordResetRequest>()
            .Where(r => r.CustomerId == customerId && r.ClosedAt == null && r.ExpiresAt > now)
            .ToListAsync(ct);

    public Task<int> CountSinceAsync(Guid customerId, DateTime since, CancellationToken ct = default) =>
        db.Set<PasswordResetRequest>().CountAsync(r => r.CustomerId == customerId && r.CreatedAt >= since, ct);

    public void Add(PasswordResetRequest request) => db.Set<PasswordResetRequest>().Add(request);
}

internal sealed class PricingSettingsRepository(AppDbContext db) : IPricingSettingsRepository
{
    public Task<PricingSettings?> GetAsync(CancellationToken ct = default) =>
        db.Set<PricingSettings>().FirstOrDefaultAsync(s => s.Id == PricingSettings.SingletonId, ct);

    public void Add(PricingSettings settings) => db.Set<PricingSettings>().Add(settings);
}

internal sealed class LoyaltyAccountRepository(AppDbContext db) : ILoyaltyAccountRepository
{
    public Task<LoyaltyAccount?> GetByCustomerAsync(Guid customerId, CancellationToken ct = default) =>
        db.Set<LoyaltyAccount>().FirstOrDefaultAsync(a => a.CustomerId == customerId, ct);

    public void Add(LoyaltyAccount account) => db.Set<LoyaltyAccount>().Add(account);
}

internal sealed class LoyaltySettingsRepository(AppDbContext db) : ILoyaltySettingsRepository
{
    public Task<LoyaltySettings?> GetAsync(CancellationToken ct = default) =>
        db.Set<LoyaltySettings>().FirstOrDefaultAsync(s => s.Id == LoyaltySettings.SingletonId, ct);

    public void Add(LoyaltySettings settings) => db.Set<LoyaltySettings>().Add(settings);
}

internal sealed class DeletedAccountFingerprintRepository(AppDbContext db) : IDeletedAccountFingerprintRepository
{
    public async Task<IReadOnlyList<DeletedAccountFingerprint>> FindAsync(IReadOnlyCollection<string> hashes, DateTime now, CancellationToken ct = default)
    {
        if (hashes.Count == 0) return [];
        return await db.Set<DeletedAccountFingerprint>().AsNoTracking()
            .Where(f => hashes.Contains(f.Hash) && f.ExpiresAt > now)
            .ToListAsync(ct);
    }

    public void Add(DeletedAccountFingerprint fingerprint) => db.Set<DeletedAccountFingerprint>().Add(fingerprint);

    public Task<int> PurgeExpiredAsync(DateTime now, CancellationToken ct = default) =>
        db.Set<DeletedAccountFingerprint>().Where(f => f.ExpiresAt <= now).ExecuteDeleteAsync(ct);
}

internal sealed class CustomerRepository(AppDbContext db) : ICustomerRepository
{
    public Task<Customer?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Customer?> GetByEmailAsync(Email email, CancellationToken ct = default) =>
        db.Customers.FirstOrDefaultAsync(c => c.Email == email, ct);

    public Task<Customer?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken ct = default) =>
        db.Customers.FirstOrDefaultAsync(c => c.GoogleSubject == googleSubject, ct);

    public Task<bool> EmailExistsAsync(Email email, CancellationToken ct = default) =>
        db.Customers.AnyAsync(c => c.Email == email, ct);

    public Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default) =>
        db.Customers.AnyAsync(c => c.Phone == phone && c.DeletedAt == null && c.EmailConfirmedAt != null && c.Id != exceptCustomerId, ct);

    public async Task<IReadOnlyList<Customer>> ListByPhoneAsync(PhoneNumber phone, CancellationToken ct = default) =>
        await db.Customers
            .Where(c => c.Phone == phone && c.DeletedAt == null)
            .OrderBy(c => c.EmailConfirmedAt == null).ThenByDescending(c => c.CreatedAt)
            .Take(5)
            .ToListAsync(ct);

    public Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default) =>
        db.Customers.FirstOrDefaultAsync(c => c.ReferralCode == referralCode, ct);

    public Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default) =>
        db.Customers.AnyAsync(c => c.ReferralCode == referralCode, ct);

    public Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default) =>
        db.Customers.CountAsync(c => c.ReferredByCustomerId == referrerId, ct);

    public async Task<IReadOnlyList<Customer>> ListUnconfirmedRegisteredAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
        await db.Customers.AsNoTracking()
            .Where(c => c.EmailConfirmedAt == null && c.DeletedAt == null && c.CreatedAt >= fromUtc && c.CreatedAt < toUtc)
            .OrderBy(c => c.CreatedAt)
            .ToListAsync(ct);

    public void Add(Customer customer) => db.Customers.Add(customer);
}
