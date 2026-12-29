using MektupApp.Domain.Common;

namespace MektupApp.Domain.Customers;

/// <summary>
/// E-posta onayı bekleyen üyelik. Form bilgileri burada tutulur; e-postaya gönderilen 6 haneli kod girilince üyelik
/// (<see cref="Customer"/>) oluşur ve bu kayıt silinir. Kodun yalnızca özeti saklanır; kısa süre geçerlidir,
/// yanlış deneme sayısı sınırlıdır. Onaylanmayan kayıtlar <see cref="Retention"/> sonunda silinir.
/// </summary>
public sealed class PendingRegistration : AggregateRoot
{
    public const int MaxFailedAttempts = 5;
    /// <summary>Bir e-posta adresine bu süre içinde gönderilebilecek en çok kod sayısı.</summary>
    public const int MaxCodesPerWindow = 5;
    public static readonly TimeSpan CodeWindow = TimeSpan.FromHours(1);
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private PendingRegistration() { } // EF Core

    public string FullName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    /// <summary>Şifreli üyelikte dolu; Google ile üyelikte boş.</summary>
    public string? PasswordHash { get; private set; }
    public string? GoogleSubject { get; private set; }
    /// <summary>"Bizi nereden duydunuz?" seçeneğinin kodu.</summary>
    public string? Channel { get; private set; }
    public string? ReferralCode { get; private set; }
    public DateOnly? BirthDate { get; private set; }

    public string CodeHash { get; private set; } = string.Empty;
    /// <summary>Kodun gönderildiği yer: e-posta adresi ya da cep telefonu (SMS / WhatsApp).</summary>
    public PasswordResetMethod CodeMethod { get; private set; }
    /// <summary>Kod WhatsApp'a gönderilemediği için e-postaya gönderildi (kod ekranında kişiye söylenir).</summary>
    public bool WhatsAppFailed { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    /// <summary>Yeni kod gönderilince ya da kod gönderilemeyince geçersizleşir.</summary>
    public DateTime? ClosedAt { get; private set; }
    public int FailedAttempts { get; private set; }

    public static PendingRegistration Create(string fullName, Email email, PhoneNumber phone, string? passwordHash, string? googleSubject,
        string? channel, string? referralCode, DateOnly? birthDate, string codeHash, DateTime now,
        PasswordResetMethod codeMethod = PasswordResetMethod.Email)
    {
        if (string.IsNullOrEmpty(passwordHash) && string.IsNullOrEmpty(googleSubject))
            throw new DomainException("Şifre zorunludur.");
        return new PendingRegistration
        {
            FullName = Guard.Required(fullName, "Ad soyad", 100),
            Email = email.Value,
            Phone = phone.Value,
            PasswordHash = passwordHash,
            GoogleSubject = googleSubject,
            Channel = channel,
            ReferralCode = Guard.Optional(referralCode, "Referans no", 20),
            BirthDate = birthDate,
            CodeHash = Guard.Required(codeHash, "Kod", 64),
            CodeMethod = codeMethod,
            CreatedAt = now,
            ExpiresAt = now + Lifetime
        };
    }

    /// <summary>Aynı bilgilerle yeni kod; bu kayıt geçersizleşir.</summary>
    public PendingRegistration Renew(string codeHash, DateTime now, PasswordResetMethod codeMethod)
    {
        Close(now);
        return Create(FullName, new Email(Email), new PhoneNumber(Phone), PasswordHash, GoogleSubject, Channel, ReferralCode,
            BirthDate, codeHash, now, codeMethod);
    }

    public int RemainingAttempts => Math.Max(0, MaxFailedAttempts - FailedAttempts);

    public bool IsUsable(DateTime now) => ClosedAt is null && now < ExpiresAt && FailedAttempts < MaxFailedAttempts;

    public void RegisterFailedAttempt() => FailedAttempts++;

    public void Close(DateTime now) => ClosedAt ??= now;

    /// <summary>WhatsApp'a gidemeyen kodun yerine e-postaya gönderilen kod.</summary>
    public void MarkWhatsAppFailed()
    {
        if (CodeMethod != PasswordResetMethod.Email) throw new DomainException("Yalnızca e-postaya gönderilen kod işaretlenebilir.");
        WhatsAppFailed = true;
    }
}

public interface IPendingRegistrationRepository
{
    Task<PendingRegistration?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<PendingRegistration>> ListByEmailAsync(string email, CancellationToken ct = default);
    /// <summary>Bu numaraya verilen andan sonra SMS veya WhatsApp ile gönderilen kod sayısı (ikisi de ücretli; numara başına sınır).</summary>
    Task<int> CountSmsSinceAsync(string phone, DateTime since, CancellationToken ct = default);
    /// <summary>Bu andan önce oluşturulmuş kayıtları siler.</summary>
    Task PurgeAsync(DateTime before, CancellationToken ct = default);
    void Add(PendingRegistration registration);
    void Remove(PendingRegistration registration);
}
