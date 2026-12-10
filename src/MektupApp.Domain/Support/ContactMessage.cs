using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using MektupApp.Domain.Common;

namespace MektupApp.Domain.Support;

/// <summary>İletişim formundaki konu seçenekleri.</summary>
public enum ContactTopic
{
    [Display(Name = "Siparişim / gönderim durumu")] Order = 0,
    [Display(Name = "Cezaevine / askere mektup kuralları")] Rules = 1,
    [Display(Name = "Ödeme ve fatura")] Payment = 2,
    [Display(Name = "Site veya uygulamada sorun")] Technical = 3,
    [Display(Name = "Öneri, şikâyet ya da diğer")] Other = 4
}

/// <summary>
/// İletişim sayfasındaki formdan gelen mesaj. Yönetim panelinde okunur; yanıt müşteriye e-posta / telefonla verilir.
/// </summary>
public sealed class ContactMessage : AggregateRoot
{
    public const int NameMax = 100, EmailMax = 200, PhoneMax = 20, BodyMax = 4000, NoteMax = 1000;

    private ContactMessage() { } // EF Core

    public string Name { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public ContactTopic Topic { get; private set; }
    public string Body { get; private set; } = string.Empty;
    /// <summary>Gönderen giriş yapmış üyeyse kimliği.</summary>
    public Guid? CustomerId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    /// <summary>Yönetimde "yanıtlandı / kapatıldı" olarak işaretlendiği an; null: bekliyor.</summary>
    public DateTime? ResolvedAt { get; private set; }
    /// <summary>Yönetimin iç notu (müşteriye gösterilmez).</summary>
    public string? Note { get; private set; }

    public bool IsResolved => ResolvedAt is not null;

    public static ContactMessage Create(string name, string email, string? phone, ContactTopic topic, string body, Guid? customerId)
    {
        if (!Enum.IsDefined(topic)) throw new DomainException("Lütfen bir konu seçin.");
        var mail = Guard.Required(email, "E-posta", EmailMax);
        if (!MailAddress.TryCreate(mail, out var parsed) || parsed.Address != mail || !mail.Contains('.'))
            throw new DomainException("Geçerli bir e-posta adresi yazın.");
        var tel = Guard.Optional(phone, "Telefon", PhoneMax);
        if (tel is not null && tel.Count(char.IsDigit) is < 10 or > 15)
            throw new DomainException("Geçerli bir telefon numarası yazın.");
        return new ContactMessage
        {
            Name = Guard.Required(name, "Ad soyad", NameMax),
            Email = mail,
            Phone = tel,
            Topic = topic,
            Body = Guard.Required(body, "Mesaj", BodyMax),
            CustomerId = customerId,
            CreatedAt = DateTime.UtcNow
        };
    }

    public void SetResolved(bool resolved) => ResolvedAt = resolved ? ResolvedAt ?? DateTime.UtcNow : null;

    public void SetNote(string? note) => Note = Guard.Optional(note, "Not", NoteMax);
}

public interface IContactMessageRepository
{
    Task<ContactMessage?> GetAsync(Guid id, CancellationToken ct = default);
    /// <summary>Yeniden eskiye; <paramref name="openOnly"/> ise yalnızca bekleyenler.</summary>
    Task<IReadOnlyList<ContactMessage>> ListAsync(bool openOnly, CancellationToken ct = default);
    Task<int> CountOpenAsync(CancellationToken ct = default);
    void Add(ContactMessage message);
    void Remove(ContactMessage message);
}
