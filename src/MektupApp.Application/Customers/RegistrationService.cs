using System.Security.Cryptography;
using System.Text;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using Microsoft.Extensions.Logging;

namespace MektupApp.Application.Customers;

/// <summary>E-posta onayı bekleyen üyelik (kod giriş ekranı için).</summary>
public sealed record PendingRegistrationDto(Guid Id, string Email, DateTime ExpiresAt, int RemainingAttempts);

/// <summary>
/// Üyelik: form bilgileri doğrulanır, e-postaya 6 haneli onay kodu gönderilir; üyelik ancak kod girilince oluşur.
/// Google'ın doğruladığı e-postada kod istenmez (<see cref="AccountService.RegisterWithGoogleAsync"/>).
/// Kod bildirim geçmişine yazılmaz, doğrudan gönderilir.
/// </summary>
public sealed class RegistrationService(
    IPendingRegistrationRepository pending,
    ICustomerRepository customers,
    AccountService accounts,
    IPasswordHasher hasher,
    IEmailSender email,
    NotificationTemplates templates,
    IUnitOfWork unitOfWork,
    ILogger<RegistrationService> logger)
{
    public const int CodeLength = 6;
    private const string InvalidCode = "Onay kodunun süresi dolmuş veya geçersiz. Lütfen yeni kod isteyin.";
    private const string NotFound = "Kayıt bilgileriniz bulunamadı veya süresi doldu. Lütfen kayıt formunu yeniden doldurun.";

    /// <summary>E-posta ve şifreyle üyelik: bilgileri doğrular ve onay kodu gönderir.</summary>
    public async Task<PendingRegistrationDto> StartAsync(RegisterCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(cmd.Password) || cmd.Password.Length < AccountService.MinPasswordLength)
            throw new AppException($"Şifre en az {AccountService.MinPasswordLength} karakter olmalıdır.");
        if (cmd.Channel is null) throw new AppException("Lütfen bizi nereden duyduğunuzu seçin.");

        var address = new Email(cmd.Email);
        var phone = new PhoneNumber(cmd.Phone);
        if (await customers.EmailExistsAsync(address, ct))
            throw new AppException("Bu e-posta adresi ile kayıtlı bir üyelik zaten var.");
        await EnsurePhoneFreeAsync(phone, ct);

        var hash = hasher.Hash(cmd.Password);
        await ValidateAsync(() => Customer.Register(cmd.FullName, address, phone, hash, channel: cmd.Channel), cmd.Channel, cmd.ReferralCode, cmd.BirthDate, ct);
        return await SendAsync((codeHash, now) => PendingRegistration.Create(cmd.FullName, address, phone, hash, null,
            cmd.Channel, cmd.ReferralCode, cmd.BirthDate, codeHash, now), address, ct);
    }

    /// <summary>Google hesabının e-postası Google tarafından doğrulanmamışsa: önce onay kodu istenir.</summary>
    public async Task<PendingRegistrationDto> StartWithGoogleAsync(GoogleRegisterCommand cmd, CancellationToken ct = default)
    {
        if (cmd.Channel is null) throw new AppException("Lütfen bizi nereden duyduğunuzu seçin.");
        if (await customers.GetByGoogleSubjectAsync(cmd.Identity.Subject, ct) is not null)
            throw new AppException("Bu Google hesabıyla zaten üyelik var. Lütfen giriş yapın.");

        var address = new Email(cmd.Identity.Email);
        var phone = new PhoneNumber(cmd.Phone);
        if (await customers.EmailExistsAsync(address, ct))
            throw new AppException("Bu e-posta adresi ile kayıtlı bir üyelik zaten var. Şifrenizle giriş yapıp Hesabım sayfasından Google'ı bağlayabilirsiniz.");
        await EnsurePhoneFreeAsync(phone, ct);

        await ValidateAsync(() => Customer.RegisterWithGoogle(cmd.FullName, address, phone, cmd.Identity.Subject, cmd.Channel),
            cmd.Channel, cmd.ReferralCode, cmd.BirthDate, ct);
        return await SendAsync((codeHash, now) => PendingRegistration.Create(cmd.FullName, address, phone, null, cmd.Identity.Subject,
            cmd.Channel, cmd.ReferralCode, cmd.BirthDate, codeHash, now), address, ct);
    }

    /// <summary>Aynı bilgilerle yeni kod gönderir; önceki kod geçersizleşir.</summary>
    public async Task<PendingRegistrationDto> ResendAsync(Guid id, CancellationToken ct = default)
    {
        var current = await LoadAsync(id, ct);
        return await SendAsync(current.Renew, new Email(current.Email), ct);
    }

    /// <summary>Kod giriş ekranı için; kayıt yoksa (onaylandı / süresi doldu) null.</summary>
    public async Task<PendingRegistrationDto?> GetAsync(Guid id, CancellationToken ct = default) =>
        await pending.GetAsync(id, ct) is { } p && !IsStale(p) ? ToDto(p) : null;

    /// <summary>Kodu doğrular ve üyeliği oluşturur.</summary>
    public async Task<AuthenticatedCustomer> ConfirmAsync(Guid id, string? code, CancellationToken ct = default)
    {
        var normalized = new string((code ?? "").Where(char.IsAsciiDigit).ToArray());
        if (normalized.Length != CodeLength) throw new AppException($"Lütfen e-postanıza gönderilen {CodeLength} haneli kodu girin.");

        var p = await LoadAsync(id, ct);
        if (!p.IsUsable(DateTime.UtcNow)) throw new AppException(InvalidCode);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(p.CodeHash), Encoding.ASCII.GetBytes(Hash(normalized))))
        {
            p.RegisterFailedAttempt();
            await unitOfWork.SaveChangesAsync(ct);
            throw new AppException(p.RemainingAttempts > 0
                ? $"Kod hatalı. {p.RemainingAttempts} deneme hakkınız kaldı."
                : "Kod hatalı ve deneme hakkınız doldu. Lütfen yeni kod isteyin.");
        }

        var address = new Email(p.Email);
        // Kod beklerken aynı e-posta / Google hesabıyla üyelik açılmış olabilir.
        if (await customers.EmailExistsAsync(address, ct)
            || (p.GoogleSubject is not null && await customers.GetByGoogleSubjectAsync(p.GoogleSubject, ct) is not null))
            throw new AppException("Bu e-posta adresi ile kayıtlı bir üyelik zaten var. Lütfen giriş yapın.");

        // Davet eden bu arada engellenmişse üyelik yine de oluşur, davet bağı kurulmaz.
        Customer? referrer = null;
        try { referrer = await accounts.FindReferrerAsync(p.Channel, p.ReferralCode, ct); }
        catch (AppException ex) { logger.LogInformation("Üyelik onayında referans no kullanılamadı: {Reason}", ex.Message); }

        var phone = new PhoneNumber(p.Phone);
        // Kod beklerken numara başka bir üyelikte kullanılmaya başlamış olabilir.
        await EnsurePhoneFreeAsync(phone, ct);
        var customer = p.GoogleSubject is { } subject
            ? Customer.RegisterWithGoogle(p.FullName, address, phone, subject, p.Channel, referrer)
            : Customer.Register(p.FullName, address, phone, p.PasswordHash ?? "", channel: p.Channel, referrer: referrer);

        foreach (var old in await pending.ListByEmailAsync(p.Email, ct)) pending.Remove(old);
        return await accounts.AddNewAsync(customer, p.BirthDate, ct);
    }

    // ---------------- yardımcılar ----------------

    private async Task ValidateAsync(Func<Customer> build, AcquisitionChannel? channel, string? referralCode, DateOnly? birthDate, CancellationToken ct)
    {
        var customer = build();
        if (birthDate is { } birth) customer.SetBirthDate(birth);
        await accounts.FindReferrerAsync(channel, referralCode, ct);
    }

    private static bool IsStale(PendingRegistration p) => p.CreatedAt + PendingRegistration.Retention <= DateTime.UtcNow;

    private async Task<PendingRegistration> LoadAsync(Guid id, CancellationToken ct) =>
        await pending.GetAsync(id, ct) is { } p && !IsStale(p) ? p : throw new AppException(NotFound);

    private async Task<PendingRegistrationDto> SendAsync(Func<string, DateTime, PendingRegistration> create, Email address, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await pending.PurgeAsync(now - PendingRegistration.Retention, ct);

        var existing = await pending.ListByEmailAsync(address.Value, ct);
        if (existing.Count(r => r.CreatedAt >= now - PendingRegistration.CodeWindow) >= PendingRegistration.MaxCodesPerWindow)
            throw new AppException("Bu e-posta adresi için çok fazla onay kodu istendi. Lütfen bir saat sonra tekrar deneyin.");
        // Yalnızca son gönderilen kod geçerlidir.
        foreach (var old in existing) old.Close(now);

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var created = create(Hash(code), now);
        pending.Add(created);
        await unitOfWork.SaveChangesAsync(ct);

        var content = templates.RegistrationCode(created.FullName, code, PendingRegistration.Lifetime, created.Id);
        SendResult result;
        try { result = await email.SendAsync(address.Value, content.EmailSubject, content.EmailText, content.EmailHtml, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Üyelik onay kodu gönderilemedi.");
            result = SendResult.Fail(ex.Message);
        }
        if (result.Success) return ToDto(created);

        logger.LogWarning("Üyelik onay kodu gönderilemedi: {Error}", result.Error);
        created.Close(DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
        throw new AppException("Onay e-postası şu an gönderilemedi. Adresinizi kontrol edip biraz sonra tekrar deneyin.");
    }

    private async Task EnsurePhoneFreeAsync(PhoneNumber phone, CancellationToken ct)
    {
        if (await customers.PhoneExistsAsync(phone, ct: ct))
            throw new AppException(AccountService.PhoneTaken);
    }

    private static PendingRegistrationDto ToDto(PendingRegistration p) => new(p.Id, p.Email, p.ExpiresAt, p.RemainingAttempts);

    private static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
