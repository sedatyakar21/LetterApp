using MektupApp.Application.Abstractions;
using MektupApp.Domain.Customers;

namespace MektupApp.Application.Customers;

/// <param name="ReferralCode">Sadece "Arkadaş" seçildiğinde dikkate alınır; boş bırakılabilir.</param>
public sealed record RegisterCommand(
    string FullName,
    string Email,
    string Phone,
    string Password,
    string? Channel = null,
    string? ReferralCode = null,
    DateOnly? BirthDate = null);

public sealed record AuthenticatedCustomer(Guid Id, string FullName, string Email, bool IsAdmin);

public sealed record AccountDto(string FullName, string Email, string Phone, DateOnly MemberSince, DateOnly? BirthDate, string ReferralCode,
    bool HasPassword = true, bool GoogleLinked = false);

/// <summary>Google'ın doğruladığı kimlik bilgileri.</summary>
/// <param name="Subject">Google hesabının kalıcı kimliği ("sub").</param>
/// <param name="EmailVerified">Google e-postanın sahibini doğruladı mı; yalnızca doğrulanmışsa mevcut hesapla eşleştirilir.</param>
public sealed record GoogleIdentity(string Subject, string Email, string FullName, bool EmailVerified);

/// <summary>Google ile kayıt formunda üyeden ayrıca istenen bilgiler.</summary>
public sealed record GoogleRegisterCommand(
    GoogleIdentity Identity,
    string FullName,
    string Phone,
    string? Channel,
    string? ReferralCode = null,
    DateOnly? BirthDate = null);

/// <param name="PasswordChangedAt">Şifre en son ne zaman değişti (UTC); bundan önce açılmış oturumlar geçersizdir.</param>
public sealed record CustomerAccess(bool IsActive, bool IsAdmin, DateTime? PasswordChangedAt)
{
    /// <param name="signedInAt">Oturumun açıldığı an; bilinmiyorsa (eski oturum) şifre kontrolü yapılamaz.</param>
    public bool AllowsSessionFrom(DateTimeOffset? signedInAt) =>
        IsActive && (PasswordChangedAt is not { } changed || signedInAt is not { } at ||
                     at.UtcDateTime >= DateTime.SpecifyKind(changed, DateTimeKind.Utc));
}

public sealed record ReferralInfoDto(string ReferralCode, int ReferredCount);

/// <summary>
/// Bilgileri doğru ama e-postası henüz onaylanmamış üye giriş yapmaya çalıştı. Giriş ekranı
/// <see cref="RegistrationService.ResumeAsync"/> ile yeni kod gönderip onay ekranına yönlendirir.
/// </summary>
public sealed class EmailNotConfirmedException(Guid customerId)
    : AppException("Üyeliğiniz henüz onaylanmadı. Size yeni bir onay kodu gönderdik.")
{
    public Guid CustomerId { get; } = customerId;
}

public sealed class AccountService(ICustomerRepository customers, IPasswordHasher hasher, IUnitOfWork unitOfWork,
    IAcquisitionChannelRepository? channels = null)
{
    public const int MinPasswordLength = 8;
    public const string PhoneTaken = "Bu cep telefonu numarası başka bir üyelikte kayıtlı.";

    /// <summary>E-postası doğrulanmış yeni üyeyi kaydeder (e-posta onayı: <see cref="RegistrationService"/>).</summary>
    internal async Task<AuthenticatedCustomer> AddNewAsync(Customer customer, DateOnly? birthDate, CancellationToken ct)
    {
        if (birthDate is { } birth) customer.SetBirthDate(birth);
        customer.AnnounceRegistered();
        await AddAsync(customer, ct);
        return ToAuth(customer);
    }

    /// <summary>Onay kodu ekranına gelen kişiyi onaysız üye olarak kaydeder (giriş yapamaz, hoş geldin bildirimi gitmez).</summary>
    internal async Task AddUnconfirmedAsync(Customer customer, DateOnly? birthDate, CancellationToken ct)
    {
        if (birthDate is { } birth) customer.SetBirthDate(birth);
        customer.RequireEmailConfirmation();
        await AddAsync(customer, ct);
    }

    /// <summary>Onaysız üyenin e-postası onaylandı: üyelik tamamlanır, hoş geldin bildirimi yayınlanır. Kaydı çağıran yapar.</summary>
    internal static AuthenticatedCustomer Complete(Customer customer)
    {
        if (customer.IsEmailConfirmed) return ToAuth(customer);
        customer.ConfirmEmail(DateTime.UtcNow);
        customer.AnnounceRegistered();
        return ToAuth(customer);
    }

    private async Task AddAsync(Customer customer, CancellationToken ct)
    {
        // Referans no rastgele üretilir; çakışma ihtimali çok düşük olsa da kontrol edilir.
        while (await customers.ReferralCodeExistsAsync(customer.ReferralCode, ct))
            customer.RegenerateReferralCode();

        customers.Add(customer);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<ReferralInfoDto?> GetReferralInfoAsync(Guid customerId, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct);
        if (c is null) return null;
        return new ReferralInfoDto(c.ReferralCode, await customers.CountReferredAsync(customerId, ct));
    }

    /// <param name="login">E-posta adresi ya da üyelikte kayıtlı cep telefonu (0555 123 45 67, 5551234567, +90 ...).</param>
    public async Task<AuthenticatedCustomer?> AuthenticateAsync(string login, string password, CancellationToken ct = default)
    {
        login = (login ?? "").Trim();
        Customer? customer;
        if (login.Contains('@'))
        {
            Email parsed;
            try { parsed = new Email(login); }
            catch (Domain.Common.DomainException) { return null; }
            customer = await customers.GetByEmailAsync(parsed, ct);
        }
        else
        {
            PhoneNumber phone;
            try { phone = new PhoneNumber(login); }
            catch (Domain.Common.DomainException) { return null; }
            // Numara onaylı üyeler arasında tekildir; onaysız kayıtlar da olabileceğinden şifresi tutan ilk üyelik seçilir.
            var matches = await customers.ListByPhoneAsync(phone, ct);
            customer = matches.FirstOrDefault(c => c.HasPassword && hasher.Verify(c.PasswordHash, password))
                ?? (matches.Count > 0 && matches.All(c => !c.HasPassword) ? matches[0] : null);
            if (customer is null) return null;
        }

        if (customer is { HasPassword: false })
            throw new AppException("Bu hesap Google ile oluşturuldu. Lütfen \"Google ile devam et\" butonunu kullanın.");
        if (customer is null || !hasher.Verify(customer.PasswordHash, password)) return null;
        if (!customer.IsActive)
            throw new AppException("Hesabınız askıya alınmıştır. Destek için bizimle iletişime geçin.");
        if (!customer.IsEmailConfirmed) throw new EmailNotConfirmedException(customer.Id);
        return ToAuth(customer);
    }

    /// <summary>Açık oturumların hâlâ geçerli olup olmadığını (engellenme / yetki / şifre değişimi) kontrol etmek için.</summary>
    public async Task<CustomerAccess?> GetAccessAsync(Guid customerId, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct);
        return c is null ? null : new CustomerAccess(c.IsActive, c.IsAdmin, c.PasswordChangedAt);
    }

    /// <summary>Aktif üyenin güncel kimlik bilgileri (mobil oturum yenilenirken); engellenmiş veya silinmişse null.</summary>
    public async Task<AuthenticatedCustomer?> GetAuthenticatedAsync(Guid customerId, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct);
        return c is { IsActive: true } ? ToAuth(c) : null;
    }

    public async Task<(string FullName, string Phone)?> GetProfileAsync(Guid customerId, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct);
        return c is null ? null : (c.FullName, c.Phone.ToString());
    }

    public async Task<AccountDto?> GetAccountAsync(Guid customerId, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct);
        return c is null ? null : new AccountDto(c.FullName, c.Email.Value, c.Phone.ToString(), c.MemberSince, c.BirthDate, c.ReferralCode,
            c.HasPassword, c.GoogleSubject is not null);
    }

    // ---------------- Google ile giriş ----------------

    /// <summary>
    /// Google hesabı bağlı üyeyi bulur; yoksa Google'ın doğruladığı e-posta ile kayıtlı üyeye bağlar.
    /// Hiçbiri yoksa null döner: üye "Google ile kayıt" formunu doldurmalıdır.
    /// </summary>
    public async Task<AuthenticatedCustomer?> SignInWithGoogleAsync(GoogleIdentity id, CancellationToken ct = default)
    {
        var customer = await customers.GetByGoogleSubjectAsync(id.Subject, ct);
        if (customer is null)
        {
            Email email;
            try { email = new Email(id.Email); }
            catch (Domain.Common.DomainException) { throw new AppException("Google hesabınızın e-posta adresi okunamadı."); }

            var byEmail = await customers.GetByEmailAsync(email, ct);
            if (byEmail is null) return null;
            if (!id.EmailVerified)
                throw new AppException("Bu e-posta ile kayıtlı bir hesap var. Şifrenizle giriş yapıp Hesabım sayfasından Google'ı bağlayabilirsiniz.");
            byEmail.LinkGoogle(id.Subject);
            await unitOfWork.SaveChangesAsync(ct);
            customer = byEmail;
        }
        if (!customer.IsActive)
            throw new AppException("Hesabınız askıya alınmıştır. Destek için bizimle iletişime geçin.");
        if (!customer.IsEmailConfirmed)
        {
            // Google adresi doğruladıysa ve üyelikteki adresle aynıysa onay kodu gerekmez.
            if (!id.EmailVerified || !string.Equals(id.Email, customer.Email.Value, StringComparison.OrdinalIgnoreCase))
                throw new EmailNotConfirmedException(customer.Id);
            if (await customers.PhoneExistsAsync(customer.Phone, customer.Id, ct)) throw new AppException(PhoneTaken);
            Complete(customer);
            await unitOfWork.SaveChangesAsync(ct);
        }
        return ToAuth(customer);
    }

    /// <summary>Google'ın doğruladığı e-posta ile üyelik. Doğrulanmamışsa <see cref="RegistrationService.StartWithGoogleAsync"/> kullanılır.</summary>
    public async Task<AuthenticatedCustomer> RegisterWithGoogleAsync(GoogleRegisterCommand cmd, CancellationToken ct = default)
    {
        if (!cmd.Identity.EmailVerified) throw new AppException("E-posta adresinizin onaylanması gerekiyor.");
        await EnsureChannelSelectableAsync(cmd.Channel, ct);
        var email = new Email(cmd.Identity.Email);
        var existing = await FindUnconfirmedOrThrowAsync(email, cmd.Identity.Subject,
            "Bu e-posta adresi ile kayıtlı bir üyelik zaten var. Şifrenizle giriş yapıp Hesabım sayfasından Google'ı bağlayabilirsiniz.", ct);

        var phone = new PhoneNumber(cmd.Phone);
        if (await customers.PhoneExistsAsync(phone, existing?.Id, ct)) throw new AppException(PhoneTaken);

        var referrer = await FindReferrerAsync(cmd.Channel, cmd.ReferralCode, ct);
        if (existing is not null)
        {
            // Onay kodu bekleyen kayıt vardı; e-postayı Google doğruladığı için üyelik hemen tamamlanır.
            existing.UpdateUnconfirmedRegistration(cmd.FullName, phone, null, cmd.Identity.Subject, cmd.Channel, referrer, cmd.BirthDate);
            var auth = Complete(existing);
            await unitOfWork.SaveChangesAsync(ct);
            return auth;
        }
        var customer = Customer.RegisterWithGoogle(cmd.FullName, email, phone, cmd.Identity.Subject,
            cmd.Channel, referrer);
        return await AddNewAsync(customer, cmd.BirthDate, ct);
    }

    /// <summary>
    /// Kayıt formu için: e-posta veya Google hesabı onaylı bir üyelikte kullanılıyorsa hata verir; onaysız bir üyelikteyse
    /// (kişi daha önce formu doldurup kodu girmemiş) o kaydı döner, form bilgileriyle güncellenecektir.
    /// </summary>
    internal async Task<Customer?> FindUnconfirmedOrThrowAsync(Email email, string? googleSubject, string emailTakenMessage, CancellationToken ct)
    {
        var byEmail = await customers.GetByEmailAsync(email, ct);
        if (byEmail is { IsEmailConfirmed: true }) throw new AppException(emailTakenMessage);
        if (googleSubject is not null && await customers.GetByGoogleSubjectAsync(googleSubject, ct) is { } bySubject
            && bySubject.Id != byEmail?.Id)
        {
            if (bySubject.IsEmailConfirmed)
                throw new AppException("Bu Google hesabıyla zaten üyelik var. Lütfen giriş yapın.");
            // Aynı Google hesabıyla başka bir adrese açılmış onaysız kayıt: Google bağlantısı yeni kayda geçer.
            // Benzersiz index yüzünden bağlantı hemen kaldırılıp kaydedilir.
            bySubject.ReleaseUnconfirmedGoogle();
            await unitOfWork.SaveChangesAsync(ct);
        }
        return byEmail;
    }

    /// <summary>Giriş yapmış üyenin hesabına Google bağlar (Hesabım sayfasından).</summary>
    public async Task LinkGoogleAsync(Guid customerId, GoogleIdentity id, CancellationToken ct = default)
    {
        var owner = await customers.GetByGoogleSubjectAsync(id.Subject, ct);
        if (owner is not null && owner.Id != customerId)
            throw new AppException("Bu Google hesabı başka bir üyeliğe bağlı.");
        var c = await customers.GetAsync(customerId, ct) ?? throw new AppException("Üyelik bulunamadı.");
        c.LinkGoogle(id.Subject);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task UnlinkGoogleAsync(Guid customerId, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct) ?? throw new AppException("Üyelik bulunamadı.");
        c.UnlinkGoogle();
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Kayıt formunda "Bizi nereden duydunuz?" seçimi zorunlu ve listedeki aktif bir seçenek olmalı.</summary>
    internal async Task EnsureChannelSelectableAsync(string? channel, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(channel)) throw new AppException("Lütfen bizi nereden duyduğunuzu seçin.");
        if (channels is null) return;
        if (await channels.GetByKeyAsync(channel, ct) is not { IsActive: true })
            throw new AppException("Geçersiz seçim: bizi nereden duydunuz? Lütfen listeden seçin.");
    }

    /// <summary>Referans no sadece "Arkadaş" seçiliyken okunur; diğer seçeneklerde gizli alanda kalan değer yok sayılır.</summary>
    internal async Task<Customer?> FindReferrerAsync(string? channel, string? referralCode, CancellationToken ct)
    {
        var code = ReferralCode.Normalize(referralCode);
        if (channel != AcquisitionChannel.Friend || code.Length == 0) return null;
        var referrer = await customers.GetByReferralCodeAsync(code, ct);
        if (referrer is null || !referrer.IsActive)
            throw new AppException("Girdiğiniz referans no bulunamadı. Lütfen kontrol edin veya boş bırakın.");
        return referrer;
    }

    /// <summary>
    /// Hesabım'dan şifre değiştirme. Şifreli hesapta mevcut şifre doğrulanır; Google ile açılmış (şifresiz) hesapta
    /// mevcut şifre istenmez, hesaba ilk şifre eklenir. Diğer cihazlardaki oturumlar kapanır; çağıran, bu oturumu
    /// dönen bilgilerle yeniden açmalıdır.
    /// </summary>
    public async Task<AuthenticatedCustomer> ChangePasswordAsync(Guid customerId, string? currentPassword, string? newPassword,
        string? newPasswordRepeat, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct);
        if (c is not { IsActive: true }) throw new AppException("Üyelik bulunamadı.");
        if (c.HasPassword && (string.IsNullOrEmpty(currentPassword) || !hasher.Verify(c.PasswordHash, currentPassword)))
            throw new AppException("Mevcut şifreniz hatalı.");
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < MinPasswordLength)
            throw new AppException($"Yeni şifre en az {MinPasswordLength} karakter olmalıdır.");
        if (newPasswordRepeat is not null && newPasswordRepeat != newPassword)
            throw new AppException("Yeni şifreler birbiriyle aynı değil.");
        if (c.HasPassword && newPassword == currentPassword)
            throw new AppException("Yeni şifre mevcut şifrenizle aynı olamaz.");

        c.ChangePasswordHash(hasher.Hash(newPassword));
        await unitOfWork.SaveChangesAsync(ct);
        return ToAuth(c);
    }

    /// <summary>Üye doğum tarihini bir kez girer; sonradan yalnızca yönetici değiştirebilir.</summary>
    public async Task SetBirthDateAsync(Guid customerId, DateOnly birthDate, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct) ?? throw new AppException("Üyelik bulunamadı.");
        c.SetBirthDate(birthDate);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static AuthenticatedCustomer ToAuth(Customer c) => new(c.Id, c.FullName, c.Email.Value, c.IsAdmin);
}
