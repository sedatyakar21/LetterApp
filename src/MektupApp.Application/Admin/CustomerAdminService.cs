using MektupApp.Application.Abstractions;
using MektupApp.Application.Customers;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;

namespace MektupApp.Application.Admin;

/// <summary>Yöneticinin müşteri hesapları üzerindeki işlemleri.</summary>
public sealed class CustomerAdminService(ICustomerRepository customers, IPendingRegistrationRepository pending, IUnitOfWork unitOfWork,
    IPasswordHasher hasher)
{
    /// <summary>
    /// Yönetici üyeye yeni şifre belirler (ör. telefonla arayıp şifresini unutan üye). Eski şifre sorulmaz;
    /// üyenin açık oturumları kapanır ve yeni şifreyle giriş yapar.
    /// </summary>
    public async Task SetPasswordAsync(Guid customerId, string? newPassword, string? confirmPassword, CancellationToken ct = default)
    {
        var customer = await customers.GetAsync(customerId, ct) ?? throw new AppException("Müşteri bulunamadı.");
        if (customer.IsDeleted) throw new AppException("Silinmiş hesabın şifresi değiştirilemez.");
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < AccountService.MinPasswordLength)
            throw new AppException($"Şifre en az {AccountService.MinPasswordLength} karakter olmalıdır.");
        if (newPassword != confirmPassword) throw new AppException("Şifreler birbiriyle aynı değil.");
        customer.ChangePasswordHash(hasher.Hash(newPassword));
        await unitOfWork.SaveChangesAsync(ct);
    }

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

    /// <summary>
    /// Yönetici, üyenin ad soyadını, e-postasını (giriş adı) ve cep telefonunu onay kodu istemeden düzeltir.
    /// E-posta ve telefon başka bir üyelikte kayıtlıysa reddedilir. Onaysız üyeliğin e-postası değiştirilemez
    /// (onay kodu o adrese bağlıdır). Döner: değişen alanların adları (değişiklik yoksa boş).
    /// </summary>
    public async Task<IReadOnlyList<string>> UpdateContactAsync(Guid customerId, string? fullName, string? email, string? phone,
        CancellationToken ct = default)
    {
        var customer = await customers.GetAsync(customerId, ct) ?? throw new AppException("Müşteri bulunamadı.");
        if (customer.IsDeleted) throw new AppException("Silinmiş hesabın bilgileri değiştirilemez.");

        Email newEmail;
        PhoneNumber newPhone;
        try { newEmail = new Email(email ?? string.Empty); }
        catch (DomainException) { throw new AppException("Geçerli bir e-posta adresi girin."); }
        try { newPhone = new PhoneNumber(phone ?? string.Empty); }
        catch (DomainException) { throw new AppException("Geçerli bir cep telefonu numarası girin (5XX XXX XX XX)."); }
        var name = fullName?.Trim() ?? string.Empty;

        var changed = new List<string>();
        if (name != customer.FullName)
        {
            customer.ChangeFullName(name);
            changed.Add("ad soyad");
        }
        if (newEmail != customer.Email)
        {
            if (!customer.IsEmailConfirmed)
                throw new AppException("Onaylanmamış üyeliğin e-postası değiştirilemez; önce üyeliği onaylayın.");
            if (await customers.EmailExistsAsync(newEmail, ct)) throw new AppException("Bu e-posta adresi başka bir üyelikte kayıtlı.");
            customer.ChangeEmail(newEmail);
            changed.Add("e-posta");
        }
        if (newPhone != customer.Phone)
        {
            if (await customers.PhoneExistsAsync(newPhone, customer.Id, ct)) throw new AppException(AccountService.PhoneTaken);
            customer.ChangePhone(newPhone);
            changed.Add("telefon");
        }
        if (changed.Count > 0) await unitOfWork.SaveChangesAsync(ct);
        return changed;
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
