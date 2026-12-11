using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Domain.Customers;

namespace MektupApp.Application.Admin;

/// <summary>Yöneticinin müşteri hesapları üzerindeki işlemleri.</summary>
public sealed class CustomerAdminService(ICustomerRepository customers, IPendingRegistrationRepository pending, IUnitOfWork unitOfWork)
{
    /// <summary>
    /// Onay kodunu girmemiş üyeliği yönetici onaylar: üye kayıt formundaki şifresiyle (ya da Google ile) giriş yapabilir,
    /// hoş geldin bildirimi gider, bekleyen onay kodları geçersizleşir.
    /// </summary>
    public async Task ConfirmMembershipAsync(Guid customerId, CancellationToken ct = default)
    {
        var customer = await customers.GetAsync(customerId, ct) ?? throw new AppException("Müşteri bulunamadı.");
        if (customer.IsDeleted) throw new AppException("Silinmiş üyelik onaylanamaz.");
        if (customer.IsEmailConfirmed) throw new AppException("Bu üyelik zaten onaylı.");
        if (await customers.PhoneExistsAsync(customer.Phone, customer.Id, ct))
            throw new AppException($"{AccountService.PhoneTaken} Önce diğer üyelikteki numarayı kontrol edin.");

        AccountService.Complete(customer);
        foreach (var p in await pending.ListByEmailAsync(customer.Email.Value, ct)) pending.Remove(p);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public Task BlockAsync(Guid customerId, Guid actingAdminId, CancellationToken ct = default) =>
        ExecuteAsync(customerId, actingAdminId, c => c.Block(), ct);

    public Task UnblockAsync(Guid customerId, Guid actingAdminId, CancellationToken ct = default) =>
        ExecuteAsync(customerId, actingAdminId, c => c.Unblock(), ct);

    public Task GrantAdminAsync(Guid customerId, Guid actingAdminId, CancellationToken ct = default) =>
        ExecuteAsync(customerId, actingAdminId, c => c.GrantAdmin(), ct);

    public Task RevokeAdminAsync(Guid customerId, Guid actingAdminId, CancellationToken ct = default) =>
        ExecuteAsync(customerId, actingAdminId, c => c.RevokeAdmin(), ct);

    /// <summary>Doğum tarihini düzeltir veya (null ile) siler. Yönetici kendi kaydında da yapabilir.</summary>
    public async Task SetBirthDateAsync(Guid customerId, DateOnly? birthDate, CancellationToken ct = default)
    {
        var customer = await customers.GetAsync(customerId, ct) ?? throw new AppException("Müşteri bulunamadı.");
        if (birthDate is { } d) customer.SetBirthDate(d, byAdmin: true);
        else customer.ClearBirthDate();
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Yönetimin özel açıklaması (boş kaydedilirse silinir). Silinmiş hesaba not yazılmaz.</summary>
    public async Task SetNoteAsync(Guid customerId, string? note, CancellationToken ct = default)
    {
        var customer = await customers.GetAsync(customerId, ct) ?? throw new AppException("Müşteri bulunamadı.");
        if (customer.IsDeleted) throw new AppException("Silinmiş hesaba açıklama eklenemez.");
        customer.SetAdminNote(note);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<DateOnly?> GetBirthDateAsync(Guid customerId, CancellationToken ct = default) =>
        (await customers.GetAsync(customerId, ct))?.BirthDate;

    private async Task ExecuteAsync(Guid customerId, Guid actingAdminId, Action<Customer> action, CancellationToken ct)
    {
        // Yöneticinin kendini kilitlemesini önle (son yönetici panele erişimini kaybetmesin).
        if (customerId == actingAdminId)
            throw new AppException("Kendi hesabınızda bu işlemi yapamazsınız.");

        var customer = await customers.GetAsync(customerId, ct) ?? throw new AppException("Müşteri bulunamadı.");
        action(customer);
        await unitOfWork.SaveChangesAsync(ct);
    }
}
