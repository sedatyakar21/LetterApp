using System.ComponentModel.DataAnnotations;
using MektupApp.Domain.Common;

namespace MektupApp.Domain.Notifications;

public enum NotificationChannel
{
    [Display(Name = "SMS")] Sms = 0,
    [Display(Name = "E-posta")] Email = 1,
    /// <summary>Mobil uygulamaya anlık bildirim (Firebase Cloud Messaging). Alıcı: cihaz kimliği.</summary>
    [Display(Name = "Anlık bildirim")] Push = 2,
    /// <summary>
    /// Müşteriye onaylı Meta şablonuyla WhatsApp mesajı. Alıcı: telefon; <see cref="Notification.Body"/> SMS metnidir
    /// (WhatsApp gönderilemezse SMS'e düşmek için), şablon değişkenleri <see cref="Notification.PushData"/>'da JSON olarak tutulur.
    /// </summary>
    [Display(Name = "WhatsApp")] WhatsApp = 3
}

/// <summary>Bildirim türleri (bayrak: ayarlarda kanal başına hangi türlerin açık olduğu tek sayıda tutulur).</summary>
[Flags]
public enum NotificationType
{
    None = 0,
    [Display(Name = "Hoş geldiniz (yeni üyelik)")] Welcome = 1,
    [Display(Name = "Sipariş alındı")] OrderPaid = 2,
    [Display(Name = "Mektup postaya verildi")] LetterShipped = 4,
    [Display(Name = "Mektup teslim edildi")] LetterDelivered = 8,
    [Display(Name = "Sipariş iptal / iade")] OrderCancelled = 16,
    [Display(Name = "MektupPuan kazanıldı")] PointsEarned = 32,
    [Display(Name = "Referans puanı kazanıldı")] ReferralPointsEarned = 64,
    /// <summary>Yöneticiye: yeni üye kaydı.</summary>
    [Display(Name = "Yeni üyelik")] AdminNewCustomer = 128,
    /// <summary>Yöneticiye: yeni sipariş (ödenen sipariş ya da ödemesi beklenen havale siparişi).</summary>
    [Display(Name = "Yeni sipariş")] AdminNewOrder = 256,
    /// <summary>Eski günlük onaysız üyelik raporu: artık gönderilmiyor, yalnızca geçmiş kayıtlar için duruyor.</summary>
    [Display(Name = "Onaylanmamış üyelikler (günlük)")] AdminUnconfirmedDaily = 512,
    /// <summary>Yöneticinin elle gönderdiği anlık bildirim (tüm üyelere ya da seçilen üyelere duyuru).</summary>
    [Display(Name = "Duyuru")] Announcement = 1024,
    /// <summary>Yönetim siparişe fatura ekledi (yalnızca anlık bildirim).</summary>
    [Display(Name = "Fatura eklendi")] InvoiceAdded = 2048,
    /// <summary>Müşteriye: havale siparişi oluştu; IBAN, tutar, açıklamaya yazılacak sipariş no ve son gün (SMS yok).</summary>
    [Display(Name = "Havale bilgileri")] BankTransferInstructions = 4096,
    /// <summary>Yöneticiye: kayıt formunu dolduran kişi 2 dakika içinde onay kodunu girmedi (kişi başına bir e-posta).</summary>
    [Display(Name = "Onaylanmamış üyelik")] AdminUnconfirmedRegistration = 8192,
    /// <summary>Yöneticiye: ertesi gün doğum günü olan üyeler (günde bir e-posta, doğum günü olan yoksa gönderilmez).</summary>
    [Display(Name = "Yarın doğum günü olan üyeler")] AdminBirthdayReminder = 16384,
    /// <summary>Yöneticiye: zamanı gelen radyo istek parçası (radyoya iletilince bir kopya; iletilemezse uyarı).</summary>
    [Display(Name = "Radyo istek parça")] AdminSongRequest = 32768
}

public enum NotificationStatus
{
    [Display(Name = "Bekliyor")] Pending = 0,
    [Display(Name = "Gönderildi")] Sent = 1,
    [Display(Name = "Başarısız")] Failed = 2
}

/// <summary>
/// Gönderilecek bir SMS / e-posta (outbox kaydı, aggregate root). Olay anında oluşturulur, arka plan servisi gönderir.
/// Sağlayıcı geçici hata verirse artan aralıklarla yeniden denenir; deneme hakkı bitince "Başarısız" olur.
/// </summary>
public sealed class Notification : AggregateRoot
{
    public const int MaxAttempts = 5;
    /// <summary>Telefon / e-posta / cihaz kimliği (Firebase kimlikleri 200 karakteri aşabilir).</summary>
    public const int RecipientMax = PushDevice.TokenMax;
    private static readonly TimeSpan[] Backoff =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2)];

    private Notification() { } // EF Core

    public Guid? CustomerId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public NotificationType Type { get; private set; }
    /// <summary>Telefon (5XXXXXXXXX), e-posta adresi veya cihazın Firebase kimliği.</summary>
    public string Recipient { get; private set; } = string.Empty;
    public string? Subject { get; private set; }
    /// <summary>SMS metni veya e-postanın düz metin hali.</summary>
    public string Body { get; private set; } = string.Empty;
    public string? HtmlBody { get; private set; }
    /// <summary>Anlık bildirimde uygulamaya giden ek veri (JSON nesnesi; ör. dokununca açılacak sayfa).</summary>
    public string? PushData { get; private set; }

    public NotificationStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTime NextAttemptAt { get; private set; }
    public string? LastError { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? SentAt { get; private set; }

    public static Notification Sms(Guid? customerId, NotificationType type, string phone, string text) =>
        Create(customerId, NotificationChannel.Sms, type, phone, null, text, null);

    public static Notification Email(Guid? customerId, NotificationType type, string email, string subject, string text, string html) =>
        Create(customerId, NotificationChannel.Email, type, email, Guard.Required(subject, "Konu", 200), text, html);

    public const int PushDataMax = 1000;

    /// <param name="deviceToken">Cihazın Firebase kimliği (<see cref="PushDevice.Token"/>).</param>
    /// <param name="data">Uygulamaya giden ek veri (JSON nesnesi).</param>
    public static Notification Push(Guid? customerId, NotificationType type, string deviceToken, string title, string text, string? data) =>
        Create(customerId, NotificationChannel.Push, type, deviceToken, Guard.Required(title, "Başlık", 200), text, null,
            Guard.Optional(data, "Bildirim verisi", PushDataMax));

    /// <param name="smsText">Kayıtta görünen metin; WhatsApp kesin olarak gönderilemezse aynı metinle SMS gider.</param>
    /// <param name="templateData">Şablon adı ve değişkenleri (JSON nesnesi).</param>
    public static Notification WhatsApp(Guid? customerId, NotificationType type, string phone, string smsText, string templateData) =>
        Create(customerId, NotificationChannel.WhatsApp, type, phone, null, smsText, null,
            Guard.Required(templateData, "Şablon verisi", PushDataMax));

    private static Notification Create(Guid? customerId, NotificationChannel channel, NotificationType type,
        string recipient, string? subject, string body, string? html, string? pushData = null)
    {
        var now = DateTime.UtcNow;
        return new Notification
        {
            CustomerId = customerId,
            Channel = channel,
            Type = type,
            Recipient = Guard.Required(recipient, "Alıcı", RecipientMax),
            Subject = subject,
            Body = Guard.Required(body, "Mesaj", 4000),
            HtmlBody = html,
            PushData = pushData,
            Status = NotificationStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now
        };
    }

    public void MarkSent(string? providerMessageId)
    {
        Attempts++;
        Status = NotificationStatus.Sent;
        ProviderMessageId = Guard.Optional(providerMessageId, "Mesaj no", 100);
        LastError = null;
        SentAt = DateTime.UtcNow;
    }

    /// <param name="permanent">Tekrar denemenin anlamı yoksa (geçersiz numara, hatalı hesap) hemen başarısız say.</param>
    public void MarkFailed(string error, bool permanent = false)
    {
        Attempts++;
        LastError = Guard.Optional(error, "Hata", 500) ?? "Bilinmeyen hata";
        if (permanent || Attempts >= MaxAttempts)
        {
            Status = NotificationStatus.Failed;
            return;
        }
        NextAttemptAt = DateTime.UtcNow + Backoff[Math.Min(Attempts - 1, Backoff.Length - 1)];
    }

    /// <summary>Yönetici, başarısız bildirimi yeniden kuyruğa alır.</summary>
    public void Retry()
    {
        if (Status == NotificationStatus.Sent) throw new DomainException("Gönderilmiş bildirim tekrar gönderilemez.");
        Status = NotificationStatus.Pending;
        Attempts = 0;
        NextAttemptAt = DateTime.UtcNow;
    }
}

/// <summary>Hangi olayda hangi kanaldan bildirim gideceği (sistemde tek kayıt).</summary>
public sealed class NotificationSettings : AggregateRoot
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000003");

    public const NotificationType DefaultSms =
        NotificationType.OrderPaid | NotificationType.LetterShipped | NotificationType.LetterDelivered |
        NotificationType.OrderCancelled | NotificationType.PointsEarned | NotificationType.ReferralPointsEarned;

    public const NotificationType DefaultEmail =
        NotificationType.Welcome | NotificationType.OrderPaid | NotificationType.LetterShipped | NotificationType.LetterDelivered |
        NotificationType.OrderCancelled | NotificationType.PointsEarned | NotificationType.ReferralPointsEarned |
        NotificationType.BankTransferInstructions;

    /// <summary>Anlık bildirimler: cihaz kaydı girişten sonra yapıldığı için "hoş geldiniz" yok.</summary>
    public const NotificationType DefaultPush =
        NotificationType.OrderPaid | NotificationType.LetterShipped | NotificationType.LetterDelivered |
        NotificationType.OrderCancelled | NotificationType.PointsEarned | NotificationType.ReferralPointsEarned |
        NotificationType.InvoiceAdded | NotificationType.BankTransferInstructions;

    /// <summary>WhatsApp şablonu olan türler (Meta'da her tür için ayrı onaylı şablon gerekir).</summary>
    public const NotificationType WhatsAppCapableTypes = NotificationType.LetterDelivered;

    /// <summary>Varsayılan: teslim bildirimi anlık bildirim yoksa WhatsApp'tan gider.</summary>
    public const NotificationType DefaultWhatsApp = NotificationType.LetterDelivered;

    /// <summary>Yalnızca anlık bildirimle gönderilen türler (SMS / e-posta metni yok).</summary>
    public const NotificationType PushOnlyTypes = NotificationType.InvoiceAdded;

    /// <summary>SMS'i olmayan türler (yalnızca anlık olanlar ve uzun bilgi içeren havale bilgileri).</summary>
    public const NotificationType NoSmsTypes = PushOnlyTypes | NotificationType.BankTransferInstructions;

    public const NotificationType AdminTypeMask =
        NotificationType.AdminNewCustomer | NotificationType.AdminNewOrder | NotificationType.AdminUnconfirmedRegistration |
        NotificationType.AdminBirthdayReminder | NotificationType.AdminSongRequest;
    public const string DefaultAdminEmails = "info@bimektubum.com";
    public const int MaxAdminEmails = 5;

    /// <summary>Kayıt formundan bu kadar süre sonra hâlâ onay kodu girilmemişse yöneticiye e-posta gider.</summary>
    public static readonly TimeSpan UnconfirmedAlertDelay = TimeSpan.FromMinutes(2);

    /// <summary>Doğum günü hatırlatmasının varsayılan saati (Türkiye saatiyle).</summary>
    public const int DefaultBirthdayReminderHour = 9;

    private NotificationSettings() { } // EF Core

    public NotificationType SmsTypes { get; private set; }
    public NotificationType EmailTypes { get; private set; }
    /// <summary>Mobil uygulamaya anlık bildirim gönderilecek olaylar.</summary>
    public NotificationType PushTypes { get; private set; }
    /// <summary>
    /// "Önce anlık bildirim, yoksa WhatsApp" kuralı uygulanan olaylar: üyenin anlık bildirim alan cihazı varsa SMS ve
    /// WhatsApp gönderilmez; yoksa WhatsApp şablonuyla gider, WhatsApp gönderilemezse (şablon yok / numara WhatsApp
    /// kullanmıyor) SMS ayarı açıksa SMS'e düşer. E-posta bu kuraldan etkilenmez.
    /// </summary>
    public NotificationType WhatsAppTypes { get; private set; }
    /// <summary>Yönetici bildirimlerinin gideceği e-posta adresleri (virgülle ayrılmış; boşsa gönderilmez).</summary>
    public string? AdminEmails { get; private set; }
    /// <summary>Yöneticiye e-posta gönderilecek olaylar (yeni üyelik / yeni sipariş / onaylanmamış üyelik).</summary>
    public NotificationType AdminTypes { get; private set; }
    /// <summary>Doğum günü hatırlatması her gün bu saatten (0–23, Türkiye saatiyle) sonra, ertesi günün doğum günleri için gönderilir.</summary>
    public int BirthdayReminderHour { get; private set; } = DefaultBirthdayReminderHour;
    public DateTime UpdatedAt { get; private set; }

    public static NotificationSettings CreateDefault() =>
        new()
        {
            Id = SingletonId, SmsTypes = DefaultSms, EmailTypes = DefaultEmail, PushTypes = DefaultPush,
            WhatsAppTypes = DefaultWhatsApp, AdminEmails = DefaultAdminEmails, AdminTypes = AdminTypeMask, BirthdayReminderHour = DefaultBirthdayReminderHour,
            UpdatedAt = DateTime.UtcNow
        };

    public bool IsEnabled(NotificationChannel channel, NotificationType type) => channel == NotificationChannel.WhatsApp
        ? type != NotificationType.None && (WhatsAppTypes & WhatsAppCapableTypes).HasFlag(type)
        : (channel == NotificationChannel.Push || (PushOnlyTypes & type) == 0) &&
        (channel != NotificationChannel.Sms || (NoSmsTypes & type) == 0) &&
        (channel switch
        {
            NotificationChannel.Sms => SmsTypes,
            NotificationChannel.Email => EmailTypes,
            _ => PushTypes
        }).HasFlag(type) && type != NotificationType.None;

    /// <summary>Bu olay için yöneticiye gidecek adresler (kapalıysa ya da adres yoksa boş).</summary>
    public IReadOnlyList<string> AdminRecipients(NotificationType type) =>
        type != NotificationType.None && AdminTypes.HasFlag(type) ? ParseEmails(AdminEmails) : [];

    /// <param name="birthdayHour">null: doğum günü hatırlatma saati değişmez.</param>
    public void UpdateAdmin(string? emails, NotificationType types, int? birthdayHour = null)
    {
        var list = ParseEmails(emails);
        if (list.Count > MaxAdminEmails) throw new DomainException($"En fazla {MaxAdminEmails} yönetici e-posta adresi girilebilir.");
        if (birthdayHour is < 0 or > 23) throw new DomainException("Doğum günü hatırlatma saati 00 ile 23 arasında olmalı.");
        AdminEmails = list.Count == 0 ? null : string.Join(", ", list);
        AdminTypes = types & AdminTypeMask;
        BirthdayReminderHour = birthdayHour ?? BirthdayReminderHour;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Virgül, noktalı virgül ya da boşlukla ayrılmış adresler; her biri doğrulanır.</summary>
    private static List<string> ParseEmails(string? emails) =>
        (emails ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(e => new MektupApp.Domain.Customers.Email(e).Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <param name="pushTypes">null: anlık bildirim ayarı değişmez.</param>
    /// <param name="whatsAppTypes">null: WhatsApp ayarı değişmez (yalnızca şablonu olan türler kabul edilir).</param>
    public void Update(NotificationType smsTypes, NotificationType emailTypes, NotificationType? pushTypes = null,
        NotificationType? whatsAppTypes = null)
    {
        SmsTypes = smsTypes;
        EmailTypes = emailTypes;
        PushTypes = pushTypes ?? PushTypes;
        WhatsAppTypes = whatsAppTypes is { } w ? w & WhatsAppCapableTypes : WhatsAppTypes;
        UpdatedAt = DateTime.UtcNow;
    }
}

public interface INotificationRepository
{
    Task<Notification?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Notification>> ListDueAsync(DateTime now, int maxCount, CancellationToken ct = default);
    Task<(IReadOnlyList<Notification> Items, int Total)> SearchAsync(NotificationChannel? channel, NotificationStatus? status,
        int page, int pageSize, CancellationToken ct = default);
    Task<NotificationSettings?> GetSettingsAsync(CancellationToken ct = default);
    /// <summary>Bu üye için bu türde bildirim var mı (onaysız üyelik uyarısının iki kez gitmemesi için).</summary>
    Task<bool> ExistsForCustomerAsync(NotificationType type, Guid customerId, CancellationToken ct = default);
    void Add(Notification notification);
    void AddSettings(NotificationSettings settings);
}
