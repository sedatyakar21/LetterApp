using System.Security.Cryptography;
using System.Text;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using Microsoft.Extensions.Logging;

namespace MektupApp.Application.Customers;

/// <summary>E-posta onayı bekleyen üyelik (kod giriş ekranı için).</summary>
/// <param name="Method">Kodun gönderildiği yer (e-posta / SMS / WhatsApp).</param>
/// <param name="SentTo">Kodun gönderildiği adres ya da maskelenmiş numara (ör. 0555 *** ** 67).</param>
/// <param name="WhatsAppFailed">Kod WhatsApp'a gönderilemediği için e-postaya gönderildi.</param>
public sealed record PendingRegistrationDto(Guid Id, string Email, DateTime ExpiresAt, int RemainingAttempts,
    PasswordResetMethod Method, string SentTo, bool WhatsAppFailed = false);

/// <summary>
/// Üyelik: form bilgileri doğrulanır, 6 haneli onay kodu gönderilir (yönetimdeki ayara göre e-postaya, SMS ile ya da WhatsApp'tan cep telefonuna) ve kişi onaysız üye olarak kaydedilir
/// (giriş yapamaz, yönetimde "onaylanmadı" görünür). Kod girilince üyelik onaylanır.
/// Google'ın doğruladığı e-postada kod istenmez (<see cref="AccountService.RegisterWithGoogleAsync"/>).
/// Kod bildirim geçmişine yazılmaz, doğrudan gönderilir.
/// </summary>
public sealed class RegistrationService(
    IPendingRegistrationRepository pending,
    ICustomerRepository customers,
    AccountService accounts,
    IPasswordHasher hasher,
    IEmailSender email,
    ISmsSender sms,
    IWhatsAppSender whatsApp,
    IPasswordResetRepository settings,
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
        var existing = await accounts.FindUnconfirmedOrThrowAsync(address, null,
            "Bu e-posta adresi ile kayıtlı bir üyelik zaten var.", ct);
        await EnsurePhoneFreeAsync(phone, existing?.Id, ct);

        var hash = hasher.Hash(cmd.Password);
        await ValidateAsync(() => Customer.Register(cmd.FullName, address, phone, hash, channel: cmd.Channel), cmd.Channel, cmd.ReferralCode, cmd.BirthDate, ct);
        var sent = await SendAsync((codeHash, now, method) => PendingRegistration.Create(cmd.FullName, address, phone, hash, null,
            cmd.Channel, cmd.ReferralCode, cmd.BirthDate, codeHash, now, method), address, phone, ct);
        await SaveUnconfirmedAsync(existing, cmd.Channel, cmd.ReferralCode, cmd.BirthDate,
            referrer => Customer.Register(cmd.FullName, address, phone, hash, channel: cmd.Channel, referrer: referrer),
            (c, referrer) => c.UpdateUnconfirmedRegistration(cmd.FullName, phone, hash, null, cmd.Channel, referrer, cmd.BirthDate), ct);
        return sent;
    }

    /// <summary>Google hesabının e-postası Google tarafından doğrulanmamışsa: önce onay kodu istenir.</summary>
    public async Task<PendingRegistrationDto> StartWithGoogleAsync(GoogleRegisterCommand cmd, CancellationToken ct = default)
    {
        if (cmd.Channel is null) throw new AppException("Lütfen bizi nereden duyduğunuzu seçin.");

        var address = new Email(cmd.Identity.Email);
        var phone = new PhoneNumber(cmd.Phone);
        var existing = await accounts.FindUnconfirmedOrThrowAsync(address, cmd.Identity.Subject,
            "Bu e-posta adresi ile kayıtlı bir üyelik zaten var. Şifrenizle giriş yapıp Hesabım sayfasından Google'ı bağlayabilirsiniz.", ct);
        await EnsurePhoneFreeAsync(phone, existing?.Id, ct);

        var subject = cmd.Identity.Subject;
        await ValidateAsync(() => Customer.RegisterWithGoogle(cmd.FullName, address, phone, subject, cmd.Channel),
            cmd.Channel, cmd.ReferralCode, cmd.BirthDate, ct);
        var sent = await SendAsync((codeHash, now, method) => PendingRegistration.Create(cmd.FullName, address, phone, null, subject,
            cmd.Channel, cmd.ReferralCode, cmd.BirthDate, codeHash, now, method), address, phone, ct);
        await SaveUnconfirmedAsync(existing, cmd.Channel, cmd.ReferralCode, cmd.BirthDate,
            referrer => Customer.RegisterWithGoogle(cmd.FullName, address, phone, subject, cmd.Channel, referrer),
            (c, referrer) => c.UpdateUnconfirmedRegistration(cmd.FullName, phone, null, subject, cmd.Channel, referrer, cmd.BirthDate), ct);
        return sent;
    }

    /// <summary>
    /// E-postası onaylanmamış üye giriş yapmaya çalıştı: kayıtlı bilgileriyle yeni onay kodu gönderilir,
    /// üye kod ekranına yönlendirilir.
    /// </summary>
    public async Task<PendingRegistrationDto> ResumeAsync(Guid customerId, CancellationToken ct = default)
    {
        var c = await customers.GetAsync(customerId, ct) ?? throw new AppException(NotFound);
        if (c.IsEmailConfirmed) throw new AppException("E-posta adresiniz zaten onaylı. Lütfen giriş yapın.");
        var referralCode = c.ReferredByCustomerId is { } referrerId ? (await customers.GetAsync(referrerId, ct))?.ReferralCode : null;
        return await SendAsync((codeHash, now, method) => PendingRegistration.Create(c.FullName, c.Email, c.Phone,
            c.HasPassword ? c.PasswordHash : null, c.GoogleSubject, c.AcquisitionChannel, referralCode, c.BirthDate, codeHash, now, method),
            c.Email, c.Phone, ct);
    }

    /// <summary>
    /// Aynı bilgilerle yeni kod gönderir; önceki kod geçersizleşir.
    /// <paramref name="byEmail"/>: WhatsApp / SMS kodu gelmeyen kişi kodu e-postasına ister (ayardan bağımsız).
    /// </summary>
    public async Task<PendingRegistrationDto> ResendAsync(Guid id, bool byEmail = false, CancellationToken ct = default)
    {
        var current = await LoadAsync(id, ct);
        return await SendAsync(current.Renew, new Email(current.Email), new PhoneNumber(current.Phone), ct,
            byEmail ? PasswordResetMethod.Email : null);
    }

    /// <summary>Kod giriş ekranı için; kayıt yoksa (onaylandı / süresi doldu) null.</summary>
    public async Task<PendingRegistrationDto?> GetAsync(Guid id, CancellationToken ct = default) =>
        await pending.GetAsync(id, ct) is { } p && !IsStale(p) ? ToDto(p) : null;

    /// <summary>Kodu doğrular ve üyeliği oluşturur.</summary>
    public async Task<AuthenticatedCustomer> ConfirmAsync(Guid id, string? code, CancellationToken ct = default)
    {
        var normalized = new string((code ?? "").Where(char.IsAsciiDigit).ToArray());
        if (normalized.Length != CodeLength) throw new AppException($"Lütfen size gönderilen {CodeLength} haneli kodu girin.");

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
        // Kod beklerken aynı e-posta / Google hesabıyla onaylı üyelik açılmış olabilir.
        // Onaysız kayıt (form doldurulunca oluşan) varsa o kayıt onaylanır.
        var existing = await accounts.FindUnconfirmedOrThrowAsync(address, p.GoogleSubject,
            "Bu e-posta adresi ile kayıtlı bir üyelik zaten var. Lütfen giriş yapın.", ct);

        // Davet eden bu arada engellenmişse üyelik yine de oluşur, davet bağı kurulmaz.
        Customer? referrer = null;
        try { referrer = await accounts.FindReferrerAsync(p.Channel, p.ReferralCode, ct); }
        catch (AppException ex) { logger.LogInformation("Üyelik onayında referans no kullanılamadı: {Reason}", ex.Message); }

        var phone = new PhoneNumber(p.Phone);
        // Kod beklerken numara başka bir üyelikte kullanılmaya başlamış olabilir.
        await EnsurePhoneFreeAsync(phone, existing?.Id, ct);
        foreach (var old in await pending.ListByEmailAsync(p.Email, ct)) pending.Remove(old);

        if (existing is not null)
        {
            // Kodu gönderilen form bilgileri geçerlidir (aynı adresle form birden çok kez doldurulmuş olabilir).
            existing.UpdateUnconfirmedRegistration(p.FullName, phone, p.PasswordHash, p.GoogleSubject, p.Channel, referrer, p.BirthDate);
            var auth = AccountService.Complete(existing);
            await unitOfWork.SaveChangesAsync(ct);
            return auth;
        }

        // Onaysız kayıt yoksa (ör. bu sürümden önce başlamış kayıt) üyelik şimdi oluşturulur.
        var customer = p.GoogleSubject is { } subject
            ? Customer.RegisterWithGoogle(p.FullName, address, phone, subject, p.Channel, referrer)
            : Customer.Register(p.FullName, address, phone, p.PasswordHash ?? "", channel: p.Channel, referrer: referrer);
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

    /// <summary>
    /// Kod yönetimdeki ayara göre (ya da <paramref name="forced"/> yöntemiyle) e-postaya, SMS ile ya da WhatsApp'tan cep telefonuna gönderilir.
    /// WhatsApp gönderimi başarısız olursa (ör. numara WhatsApp kullanmıyor) kod e-postaya gönderilir.
    /// </summary>
    private async Task<PendingRegistrationDto> SendAsync(Func<string, DateTime, PasswordResetMethod, PendingRegistration> create,
        Email address, PhoneNumber phone, CancellationToken ct, PasswordResetMethod? forced = null)
    {
        var now = DateTime.UtcNow;
        await pending.PurgeAsync(now - PendingRegistration.Retention, ct);
        var method = forced ?? (await settings.GetSettingsAsync(ct))?.RegistrationCodeMethod ?? PasswordResetMethod.Email;

        var existing = await pending.ListByEmailAsync(address.Value, ct);
        if (existing.Count(r => r.CreatedAt >= now - PendingRegistration.CodeWindow) >= PendingRegistration.MaxCodesPerWindow)
            throw new AppException("Bu e-posta adresi için çok fazla onay kodu istendi. Lütfen bir saat sonra tekrar deneyin.");
        // SMS ve WhatsApp ücretli: farklı e-postalarla aynı numaraya sınırsız kod gönderilemesin.
        if (method != PasswordResetMethod.Email
            && await pending.CountSmsSinceAsync(phone.Value, now - PendingRegistration.CodeWindow, ct) >= PendingRegistration.MaxCodesPerWindow)
            throw new AppException("Bu telefon numarası için çok fazla onay kodu istendi. Lütfen bir saat sonra tekrar deneyin.");
        // Yalnızca son gönderilen kod geçerlidir.
        foreach (var old in existing) old.Close(now);

        var (created, result) = await CreateAndSendAsync(create, method, address, phone, now, ct);
        if (result.Success) return ToDto(created);

        logger.LogWarning("Üyelik onay kodu gönderilemedi ({Method}): {Error}", method, result.Error);
        created.Close(DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);

        if (method == PasswordResetMethod.WhatsApp)
        {
            // WhatsApp'a gidemeyen kod e-postaya gönderilir; kişi kod ekranında e-postasına gönderildiğini görür.
            (created, result) = await CreateAndSendAsync(create, PasswordResetMethod.Email, address, phone, DateTime.UtcNow, ct,
                whatsAppFailed: true);
            if (result.Success) return ToDto(created);
            logger.LogWarning("Üyelik onay kodu e-postaya da gönderilemedi: {Error}", result.Error);
            created.Close(DateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(ct);
        }

        throw new AppException(method switch
        {
            PasswordResetMethod.Sms => "Onay kodu SMS'i şu an gönderilemedi. Cep telefonu numaranızı kontrol edip biraz sonra tekrar deneyin.",
            PasswordResetMethod.WhatsApp => "Onay kodu WhatsApp'tan ve e-postayla şu an gönderilemedi. Numaranızı ve e-posta adresinizi kontrol edip biraz sonra tekrar deneyin.",
            _ => "Onay e-postası şu an gönderilemedi. Adresinizi kontrol edip biraz sonra tekrar deneyin."
        });
    }

    private async Task<(PendingRegistration Created, SendResult Result)> CreateAndSendAsync(
        Func<string, DateTime, PasswordResetMethod, PendingRegistration> create, PasswordResetMethod method,
        Email address, PhoneNumber phone, DateTime now, CancellationToken ct, bool whatsAppFailed = false)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var created = create(Hash(code), now, method);
        if (whatsAppFailed) created.MarkWhatsAppFailed();
        pending.Add(created);
        await unitOfWork.SaveChangesAsync(ct);

        try
        {
            if (method == PasswordResetMethod.Sms)
                return (created, await sms.SendAsync(phone.Value, templates.RegistrationSms(code, PendingRegistration.Lifetime), ct));
            if (method == PasswordResetMethod.WhatsApp)
                return (created, await whatsApp.SendCodeAsync(phone.Value, code, ct));
            var content = templates.RegistrationCode(created.FullName, code, PendingRegistration.Lifetime, created.Id);
            return (created, await email.SendAsync(address.Value, content.EmailSubject, content.EmailText, content.EmailHtml, ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Üyelik onay kodu gönderilemedi.");
            return (created, SendResult.Fail(ex.Message));
        }
    }

    private async Task EnsurePhoneFreeAsync(PhoneNumber phone, Guid? exceptCustomerId, CancellationToken ct)
    {
        if (await customers.PhoneExistsAsync(phone, exceptCustomerId, ct))
            throw new AppException(AccountService.PhoneTaken);
    }

    /// <summary>
    /// Kod gönderildi: kişi onaysız üye olarak kaydedilir (yönetimde görünür) ya da önceki onaysız kaydı güncellenir.
    /// Kayıt başarısız olursa (ör. aynı anda iki form) kod yine geçerlidir; üyelik kod girilince oluşturulur.
    /// </summary>
    private async Task SaveUnconfirmedAsync(Customer? existing, AcquisitionChannel? channel, string? referralCode, DateOnly? birthDate,
        Func<Customer?, Customer> create, Action<Customer, Customer?> update, CancellationToken ct)
    {
        try
        {
            var referrer = await accounts.FindReferrerAsync(channel, referralCode, ct);
            if (existing is null)
            {
                await accounts.AddUnconfirmedAsync(create(referrer), birthDate, ct);
                return;
            }
            update(existing, referrer);
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Onaysız üye kaydedilemedi; üyelik onay kodu girilince oluşturulacak.");
        }
    }

    private static PendingRegistrationDto ToDto(PendingRegistration p) => new(p.Id, p.Email, p.ExpiresAt, p.RemainingAttempts,
        p.CodeMethod, p.CodeMethod == PasswordResetMethod.Email ? p.Email : MaskPhone(p.Phone), p.WhatsAppFailed);

    /// <summary>5551234567 → 0555 *** ** 67</summary>
    private static string MaskPhone(string phone) =>
        phone.Length == 10 ? $"0{phone[..3]} *** ** {phone[8..]}" : phone;

    private static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
