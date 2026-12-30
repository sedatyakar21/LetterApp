using System.Text.Json;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Notifications;
using Microsoft.Extensions.Logging;

namespace MektupApp.Application.Notifications;

public sealed record NotificationRowDto(
    Guid Id,
    Guid? CustomerId,
    NotificationChannel Channel,
    NotificationType Type,
    string Recipient,
    string? Subject,
    string Body,
    NotificationStatus Status,
    int Attempts,
    string? LastError,
    DateTime CreatedAt,
    DateTime? SentAt);

public sealed record NotificationSettingsDto(NotificationType SmsTypes, NotificationType EmailTypes,
    bool SmsSimulation, string SmsProvider, bool EmailSimulation, string EmailProvider)
{
    public string? AdminEmails { get; init; }
    public NotificationType AdminTypes { get; init; }
    public int BirthdayReminderHour { get; init; } = NotificationSettings.DefaultBirthdayReminderHour;
    public NotificationType PushTypes { get; init; }
    /// <summary>"Önce anlık bildirim, yoksa WhatsApp" açık olaylar.</summary>
    public NotificationType WhatsAppTypes { get; init; }
    public bool PushSimulation { get; init; } = true;
    public string PushProvider { get; init; } = "";
    /// <summary>Anlık bildirim için kayıtlı cihaz sayısı (tüm üyeler).</summary>
    public int PushDeviceCount { get; init; }
}

/// <summary>
/// Bildirimleri kuyruğa ekler: ayarlarda açık olan her kanal için bir kayıt oluşturur. "Önce anlık, yoksa WhatsApp"
/// açık olaylarda (<see cref="NotificationSettings.WhatsAppTypes"/>) telefon kanalı tektir: anlık bildirim alan cihaz
/// varsa yalnızca anlık bildirim, yoksa WhatsApp (şablon tanımlıysa), o da yoksa SMS.
/// </summary>
public sealed class NotificationService(
    INotificationRepository notifications,
    ICustomerRepository customers,
    IPushDeviceRepository devices,
    IUnitOfWork unitOfWork,
    IWhatsAppSender? whatsApp = null)
{
    public async Task EnqueueAsync(Guid customerId, NotificationContent content, CancellationToken ct = default)
    {
        var customer = await customers.GetAsync(customerId, ct);
        if (customer is null || !customer.IsActive) return;

        var settings = await GetSettingsAsync(ct);
        var pushTargets = content.Push is not null && settings.IsEnabled(NotificationChannel.Push, content.Type)
            ? await devices.ListByCustomerAsync(customerId, ct)
            : [];
        var smsEnabled = settings.IsEnabled(NotificationChannel.Sms, content.Type);

        if (!settings.IsEnabled(NotificationChannel.WhatsApp, content.Type))
        {
            if (smsEnabled) notifications.Add(Notification.Sms(customerId, content.Type, customer.Phone.Value, content.SmsText));
        }
        else if (pushTargets.Count == 0)
        {
            // Anlık bildirim alamıyor: WhatsApp (gönderilemezse kuyruk SMS'e düşer), şablon tanımlı değilse doğrudan SMS.
            if (content.WhatsApp is { } wa && whatsApp?.CanSendTemplate(wa.Template) == true)
                notifications.Add(Notification.WhatsApp(customerId, content.Type, customer.Phone.Value, content.SmsText,
                    WhatsAppData(wa, smsFallback: smsEnabled)));
            else if (smsEnabled)
                notifications.Add(Notification.Sms(customerId, content.Type, customer.Phone.Value, content.SmsText));
        }

        if (settings.IsEnabled(NotificationChannel.Email, content.Type))
            notifications.Add(Notification.Email(customerId, content.Type, customer.Email.Value,
                content.EmailSubject, content.EmailText, content.EmailHtml));
        // Anlık bildirim: üyenin kayıtlı her cihazına ayrı kayıt (biri geçersizse diğerleri etkilenmez).
        if (content.Push is { } push && pushTargets.Count > 0)
            AddPush(customerId, content.Type, push, pushTargets);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>WhatsApp kaydının şablon verisi; <paramref name="smsFallback"/>: kesin hatada aynı metinle SMS gönderilsin mi.</summary>
    public static string WhatsAppData(WhatsAppContent wa, bool smsFallback) =>
        JsonSerializer.Serialize(new WhatsAppPayload(wa.Template, wa.BodyParams, wa.ButtonParam, smsFallback));

    internal void AddPush(Guid? customerId, NotificationType type, PushContent push, IEnumerable<PushDevice> targets)
    {
        var data = JsonSerializer.Serialize(push.Data);
        foreach (var d in targets)
            notifications.Add(Notification.Push(customerId, type, d.Token, push.Title, push.Body, data));
    }

    internal async Task<NotificationSettings> GetSettingsAsync(CancellationToken ct)
    {
        var settings = await notifications.GetSettingsAsync(ct);
        if (settings is not null) return settings;
        settings = NotificationSettings.CreateDefault();
        notifications.AddSettings(settings);
        return settings;
    }
}

/// <summary>WhatsApp bildirim kaydında (<see cref="Notification.PushData"/>) tutulan şablon verisi.</summary>
public sealed record WhatsAppPayload(string Template, IReadOnlyList<string> Params, string? Button, bool SmsFallback);

/// <summary>
/// Kuyruktaki bildirimleri gönderir (arka plan servisi çağırır). Hata olursa kayıt üzerinde yeniden deneme planlanır.
/// WhatsApp mesajı kesin olarak gönderilemezse (deneme hakkı bitti / numara WhatsApp kullanmıyor) aynı metinle SMS kuyruğa eklenir.
/// </summary>
public sealed class NotificationDispatcher(
    INotificationRepository notifications,
    ISmsSender sms,
    IEmailSender email,
    IPushSender push,
    IPushDeviceRepository devices,
    IUnitOfWork unitOfWork,
    ILogger<NotificationDispatcher> logger,
    IWhatsAppSender? whatsApp = null)
{
    public async Task<int> SendDueAsync(int maxCount, CancellationToken ct = default)
    {
        var due = await notifications.ListDueAsync(DateTime.UtcNow, maxCount, ct);
        foreach (var n in due)
        {
            SendResult result;
            var payload = n.Channel == NotificationChannel.WhatsApp ? ParseWhatsApp(n.PushData) : null;
            try
            {
                result = n.Channel switch
                {
                    NotificationChannel.Sms => await sms.SendAsync(n.Recipient, n.Body, ct),
                    NotificationChannel.Email => await email.SendAsync(n.Recipient, n.Subject ?? "", n.Body, n.HtmlBody ?? n.Body, ct),
                    NotificationChannel.WhatsApp => payload is null || whatsApp is null
                        ? SendResult.Fail("WhatsApp şablon verisi okunamadı.", permanent: true)
                        : await whatsApp.SendTemplateAsync(n.Recipient, payload.Template, payload.Params, payload.Button, ct),
                    _ => await push.SendAsync(n.Recipient, n.Subject ?? "", n.Body, PushData(n.PushData), ct)
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Bildirim gönderilemedi: {Id}", n.Id);
                result = SendResult.Fail(ex.Message);
            }

            if (result.Success) n.MarkSent(result.MessageId);
            else n.MarkFailed(result.Error ?? "Bilinmeyen hata", result.Permanent);
            // WhatsApp artık denenmeyecek: müşteri bildirimsiz kalmasın, aynı metin SMS ile gider.
            if (n.Channel == NotificationChannel.WhatsApp && n.Status == NotificationStatus.Failed && payload?.SmsFallback != false)
                notifications.Add(Notification.Sms(n.CustomerId, n.Type, n.Recipient, n.Body));
            // Firebase cihaz kimliğini tanımıyor (uygulama silinmiş / kimlik yenilenmiş): cihaz kaydı silinir.
            if (n.Channel == NotificationChannel.Push && !result.Success && result.Permanent &&
                await devices.GetByTokenAsync(n.Recipient, ct) is { } device)
                devices.Remove(device);
            await unitOfWork.SaveChangesAsync(ct);
        }
        return due.Count;
    }

    private static WhatsAppPayload? ParseWhatsApp(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<WhatsAppPayload>(json); }
        catch (JsonException) { return null; }
    }

    private static IReadOnlyDictionary<string, string> PushData(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string>();
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>(); }
        catch (JsonException) { return new Dictionary<string, string>(); }
    }
}

/// <summary>Yönetim paneli: bildirim ayarları, gönderim geçmişi, yeniden deneme ve test gönderimi.</summary>
public sealed class NotificationAdminService(
    INotificationRepository notifications,
    NotificationService service,
    NotificationTemplates templates,
    ISmsSender sms,
    IEmailSender email,
    IPushSender push,
    IPushDeviceRepository devices,
    ICustomerRepository customers,
    IUnitOfWork unitOfWork)
{
    public async Task<NotificationSettingsDto> GetSettingsAsync(CancellationToken ct = default)
    {
        var s = await service.GetSettingsAsync(ct);
        return new NotificationSettingsDto(s.SmsTypes, s.EmailTypes, sms.IsSimulation, sms.ProviderName, email.IsSimulation, email.ProviderName)
        {
            AdminEmails = s.AdminEmails,
            AdminTypes = s.AdminTypes,
            BirthdayReminderHour = s.BirthdayReminderHour,
            PushTypes = s.PushTypes,
            WhatsAppTypes = s.WhatsAppTypes,
            PushSimulation = push.IsSimulation,
            PushProvider = push.ProviderName,
            PushDeviceCount = await devices.CountAsync(ct)
        };
    }

    /// <summary>Yönetici bildirimleri: adresler (virgülle) ve açık olaylar.</summary>
    /// <param name="birthdayHour">Doğum günü hatırlatma saati (null: değişmez).</param>
    public async Task UpdateAdminSettingsAsync(string? emails, NotificationType types, CancellationToken ct = default,
        int? birthdayHour = null)
    {
        try { (await service.GetSettingsAsync(ct)).UpdateAdmin(emails, types, birthdayHour); }
        catch (DomainException ex) { throw new AppException(ex.Message); }
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <param name="pushTypes">null: anlık bildirim ayarı değişmez.</param>
    /// <param name="whatsAppTypes">null: "önce anlık, yoksa WhatsApp" ayarı değişmez.</param>
    public async Task UpdateSettingsAsync(NotificationType smsTypes, NotificationType emailTypes, CancellationToken ct = default,
        NotificationType? pushTypes = null, NotificationType? whatsAppTypes = null)
    {
        (await service.GetSettingsAsync(ct)).Update(smsTypes, emailTypes, pushTypes, whatsAppTypes);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<NotificationRowDto>> SearchAsync(NotificationChannel? channel, NotificationStatus? status,
        int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        var (items, total) = await notifications.SearchAsync(channel, status, page, pageSize, ct);
        return new PagedResult<NotificationRowDto>(items.Select(n => new NotificationRowDto(n.Id, n.CustomerId, n.Channel, n.Type,
            n.Recipient, n.Subject, n.Body, n.Status, n.Attempts, n.LastError, n.CreatedAt, n.SentAt)).ToList(), page, pageSize, total);
    }

    public async Task<string?> GetEmailHtmlAsync(Guid id, CancellationToken ct = default) =>
        (await notifications.GetAsync(id, ct)) is { Channel: NotificationChannel.Email } n ? n.HtmlBody : null;

    public async Task RetryAsync(Guid id, CancellationToken ct = default)
    {
        var n = await notifications.GetAsync(id, ct) ?? throw new AppException("Bildirim bulunamadı.");
        n.Retry();
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Ayarları denemek için test mesajı kuyruğa ekler (birkaç saniye içinde gönderilir). Anlık bildirimde alıcı,
    /// üyenin e-posta adresidir: üyenin uygulamada kayıtlı tüm cihazlarına gider.
    /// </summary>
    /// <returns>Kuyruğa eklenen mesaj sayısı.</returns>
    public async Task<int> SendTestAsync(NotificationChannel channel, string recipient, CancellationToken ct = default)
    {
        var content = templates.Test();
        if (channel == NotificationChannel.Push)
        {
            Email address;
            try { address = new Email(recipient); }
            catch (DomainException ex) { throw new AppException(ex.Message); }
            var customer = await customers.GetByEmailAsync(address, ct) ?? throw new AppException("Bu e-posta adresiyle kayıtlı üye bulunamadı.");
            var targets = await devices.ListByCustomerAsync(customer.Id, ct);
            if (targets.Count == 0)
                throw new AppException("Bu üyenin anlık bildirim için kayıtlı cihazı yok. Üyenin mobil uygulamaya giriş yapıp bildirim izni vermesi gerekir.");
            service.AddPush(customer.Id, NotificationType.None, content.Push!, targets);
            await unitOfWork.SaveChangesAsync(ct);
            return targets.Count;
        }
        if (channel == NotificationChannel.Sms)
        {
            PhoneNumber phone;
            try { phone = new PhoneNumber(recipient); }
            catch (DomainException ex) { throw new AppException(ex.Message); }
            notifications.Add(Notification.Sms(null, NotificationType.None, phone.Value, content.SmsText));
        }
        else
        {
            Email address;
            try { address = new Email(recipient); }
            catch (DomainException ex) { throw new AppException(ex.Message); }
            notifications.Add(Notification.Email(null, NotificationType.None, address.Value, content.EmailSubject, content.EmailText, content.EmailHtml));
        }
        await unitOfWork.SaveChangesAsync(ct);
        return 1;
    }
}

/// <summary>
/// Yöneticiye e-posta: yeni üyelik ve yeni sipariş. Adresler ve açık olaylar Yönetim → Bildirimler'deki
/// "Yönetici bildirimleri" ayarından gelir. Havale siparişinde e-posta sipariş oluşunca gider; yönetici ödemeyi
/// onayladığında (LetterPaid) ikinci kez gönderilmez.
/// </summary>
public sealed class AdminNotificationHandlers(
    NotificationService service,
    INotificationRepository notifications,
    NotificationTemplates templates,
    ICustomerRepository customers,
    ILetterRepository letters,
    IUnitOfWork unitOfWork) :
    IDomainEventHandler<CustomerRegistered>,
    IDomainEventHandler<LetterPaid>,
    IDomainEventHandler<BankTransferOrderPlaced>
{
    public async Task HandleAsync(CustomerRegistered e, CancellationToken ct)
    {
        var c = await customers.GetAsync(e.CustomerId, ct);
        if (c is null) return;
        await EnqueueAsync(templates.AdminNewCustomer(c.FullName, c.Email.Value, c.Phone.Value, c.Id), ct);
    }

    public async Task HandleAsync(LetterPaid e, CancellationToken ct)
    {
        var letter = await letters.GetAsync(e.LetterId, ct);
        if (letter is null || letter.PaymentMethod == PaymentMethod.BankTransfer) return;
        await OrderAsync(letter, e.CustomerId, e.Amount, bankTransfer: false, ct);
    }

    public async Task HandleAsync(BankTransferOrderPlaced e, CancellationToken ct)
    {
        var letter = await letters.GetAsync(e.LetterId, ct);
        if (letter is null) return;
        await OrderAsync(letter, e.CustomerId, e.Amount, bankTransfer: true, ct);
    }

    private async Task OrderAsync(Letter letter, Guid customerId, decimal amount, bool bankTransfer, CancellationToken ct)
    {
        var customer = await customers.GetAsync(customerId, ct);
        var method = bankTransfer ? "Havale / EFT"
            : amount == 0 ? "MektupPuan / kampanya (ücretsiz)"
            : letter.PaymentMethod == PaymentMethod.Mobile ? "Mobil ödeme" : "Kredi / banka kartı";
        await EnqueueAsync(templates.AdminNewOrder(letter.OrderNo, customer?.FullName ?? "—",
            letter.Recipient.FullName, letter.Recipient.Address.City, amount, method, bankTransfer, letter.Id), ct);
    }

    private async Task EnqueueAsync(NotificationContent content, CancellationToken ct)
    {
        var settings = await service.GetSettingsAsync(ct);
        var recipients = settings.AdminRecipients(content.Type);
        foreach (var to in recipients)
            notifications.Add(Notification.Email(null, content.Type, to, content.EmailSubject, content.EmailText, content.EmailHtml));
        await unitOfWork.SaveChangesAsync(ct);
    }
}

/// <summary>Üyelik ve mektup olaylarında müşteriye bildirim kuyruğa ekler.</summary>
public sealed class NotificationEventHandlers(
    NotificationService service,
    NotificationTemplates templates,
    ICustomerRepository customers,
    ILetterRepository letters,
    MektupApp.Application.Payments.PaymentService payments) :
    IDomainEventHandler<CustomerRegistered>,
    IDomainEventHandler<BankTransferOrderPlaced>,
    IDomainEventHandler<LetterPaid>,
    IDomainEventHandler<LetterShipped>,
    IDomainEventHandler<LetterDelivered>,
    IDomainEventHandler<LetterCancelledAfterPayment>,
    IDomainEventHandler<LetterInvoiceAdded>
{
    /// <summary>Havale siparişi oluştu: müşteriye hesap bilgileri, tutar, sipariş no ve son gün.</summary>
    public async Task HandleAsync(BankTransferOrderPlaced e, CancellationToken ct)
    {
        var bank = await payments.GetBankTransferInstructionsAsync(e.LetterId, e.CustomerId, ct);
        if (bank is null) return; // sipariş bu arada kapandı / değişti
        await WithLetterAsync(e.LetterId, e.CustomerId, (name, letter) => templates.BankTransferInstructions(name,
            letter.Recipient.FullName, bank.BankName, bank.AccountHolder, bank.Iban, bank.Amount, bank.Reference, bank.DueAt, letter.Id), ct);
    }

    public Task HandleAsync(LetterInvoiceAdded e, CancellationToken ct) =>
        WithLetterAsync(e.LetterId, e.CustomerId, (_, letter) => templates.InvoiceAdded(letter.Recipient.FullName, letter.Id), ct);

    public async Task HandleAsync(CustomerRegistered e, CancellationToken ct)
    {
        var c = await customers.GetAsync(e.CustomerId, ct);
        if (c is not null) await service.EnqueueAsync(c.Id, templates.Welcome(c.FullName, c.ReferralCode), ct);
    }

    public Task HandleAsync(LetterPaid e, CancellationToken ct) =>
        WithLetterAsync(e.LetterId, e.CustomerId, (name, letter) => templates.OrderPaid(name, letter.Recipient.FullName, e.Amount, letter.Id), ct);

    public Task HandleAsync(LetterShipped e, CancellationToken ct) =>
        WithLetterAsync(e.LetterId, e.CustomerId, (name, letter) => templates.LetterShipped(name, letter.Recipient.FullName, e.TrackingCode, letter.Id), ct);

    public Task HandleAsync(LetterDelivered e, CancellationToken ct) =>
        WithLetterAsync(e.LetterId, e.CustomerId, (name, letter) => templates.LetterDelivered(name, letter.Recipient.FullName, letter.Id), ct);

    public Task HandleAsync(LetterCancelledAfterPayment e, CancellationToken ct) =>
        WithLetterAsync(e.LetterId, e.CustomerId, (name, letter) => templates.OrderCancelled(name, letter.Recipient.FullName, e.RefundAmount, letter.Id), ct);

    private async Task WithLetterAsync(Guid letterId, Guid customerId, Func<string, Letter, NotificationContent> build, CancellationToken ct)
    {
        var customer = await customers.GetAsync(customerId, ct);
        var letter = await letters.GetAsync(letterId, ct);
        if (customer is null || letter is null) return;
        await service.EnqueueAsync(customerId, build(customer.FullName, letter), ct);
    }
}
