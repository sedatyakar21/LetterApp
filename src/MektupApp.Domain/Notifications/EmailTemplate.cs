using MektupApp.Domain.Common;

namespace MektupApp.Domain.Notifications;

/// <summary>Yönetimden düzenlenebilen e-posta şablonları.</summary>
public enum EmailTemplateKey
{
    Welcome = 1,
    OrderPaid = 2,
    LetterShipped = 3,
    LetterDelivered = 4,
    OrderCancelled = 5,
    OrderCancelledWithRefund = 6,
    PointsEarned = 7,
    ReferralPointsEarned = 8,
    PasswordReset = 9,
    RegistrationCode = 10,
    EmailChangeCode = 11,
    AccountDeleted = 12,
    AdminNewCustomer = 13,
    AdminNewOrder = 14,
    AdminNewBankTransferOrder = 15,
    Test = 16,
    // 17: kaldırılan günlük onaysız üyelik raporu (değer tekrar kullanılmasın).
    BankTransferInstructions = 18,
    AdminUnconfirmedRegistration = 19,
    AdminBirthdayReminder = 20,
    AdminSongRequestForwarded = 21,
    AdminSongRequestFailed = 22
}

/// <summary>
/// Bir e-posta şablonunun yönetimde düzenlenmiş hâli. Kayıt yoksa koddaki varsayılan metin kullanılır;
/// "varsayılana dön" kaydı siler. Metinlerde {Ad} gibi yer tutucular ve **kalın** yazı kullanılabilir.
/// Butonun bağlantısı ve e-postanın alt bilgisi değiştirilemez (kodda belirlenir).
/// </summary>
public sealed class EmailTemplate : AggregateRoot
{
    public const int SubjectMax = 200;
    public const int HeadingMax = 200;
    public const int BodyMax = 4000;
    public const int ButtonTextMax = 60;

    private EmailTemplate() { } // EF Core

    public EmailTemplateKey Key { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public string Heading { get; private set; } = string.Empty;
    /// <summary>Paragraflar boş satırla ayrılır; tek satır sonu satır atlatır.</summary>
    public string Body { get; private set; } = string.Empty;
    public string ButtonText { get; private set; } = string.Empty;
    public DateTime UpdatedAt { get; private set; }
    public string UpdatedBy { get; private set; } = string.Empty;

    public static EmailTemplate Create(EmailTemplateKey key, string subject, string heading, string body, string buttonText, string updatedBy)
    {
        if (!Enum.IsDefined(key)) throw new DomainException("Geçersiz şablon.");
        var t = new EmailTemplate { Id = Guid.NewGuid(), Key = key };
        t.Update(subject, heading, body, buttonText, updatedBy);
        return t;
    }

    public void Update(string subject, string heading, string body, string buttonText, string updatedBy)
    {
        Subject = Guard.Required(subject, "Konu", SubjectMax);
        Heading = Guard.Required(heading, "Başlık", HeadingMax);
        Body = Guard.Required(body?.Replace("\r\n", "\n"), "Metin", BodyMax);
        ButtonText = Guard.Required(buttonText, "Buton yazısı", ButtonTextMax);
        UpdatedBy = Guard.Required(updatedBy, "Güncelleyen", 200);
        UpdatedAt = DateTime.UtcNow;
    }
}

public interface IEmailTemplateRepository
{
    Task<IReadOnlyList<EmailTemplate>> ListAsync(CancellationToken ct = default);
    Task<EmailTemplate?> GetAsync(EmailTemplateKey key, CancellationToken ct = default);
    void Add(EmailTemplate template);
    void Remove(EmailTemplate template);
}
