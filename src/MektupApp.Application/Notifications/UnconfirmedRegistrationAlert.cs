using MektupApp.Application.Abstractions;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

/// <summary>
/// Onaylanmamış üyelik uyarısı: kayıt formunu dolduran kişi <see cref="NotificationSettings.UnconfirmedAlertDelay"/> (2 dakika)
/// içinde onay kodunu girmediyse yöneticilere e-posta gider (kişi başına bir kez). Yönetim → Bildirimler'deki
/// "Yönetici bildirimleri" ayarından açılıp kapatılır. Arka plan servisi düzenli aralıklarla <see cref="SendDueAsync"/>'i çağırır.
/// </summary>
public sealed class UnconfirmedRegistrationAlert(
    NotificationService service,
    INotificationRepository notifications,
    ICustomerRepository customers,
    NotificationTemplates templates,
    IUnitOfWork unitOfWork)
{
    /// <summary>
    /// Bundan daha eski kayıtlar için uyarı gönderilmez: uygulama uzun süre kapalı kaldıysa ya da özellik ilk açıldığında
    /// eski kayıtlar için toplu e-posta gitmesin.
    /// </summary>
    public static readonly TimeSpan Lookback = TimeSpan.FromHours(1);

    /// <returns>Uyarı gönderilen kişi sayısı.</returns>
    public async Task<int> SendDueAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var settings = await service.GetSettingsAsync(ct);
        var recipients = settings.AdminRecipients(NotificationType.AdminUnconfirmedRegistration);
        if (recipients.Count == 0) return 0;

        var people = await customers.ListUnconfirmedRegisteredAsync(nowUtc - Lookback, nowUtc - NotificationSettings.UnconfirmedAlertDelay, ct);
        var sent = 0;
        foreach (var c in people)
        {
            if (await notifications.ExistsForCustomerAsync(NotificationType.AdminUnconfirmedRegistration, c.Id, ct)) continue;
            var content = templates.AdminUnconfirmedRegistration(c.FullName, c.Email.Value, c.Phone.Value, c.CreatedAt, c.Id);
            // Kayıt üyeye bağlanır: tekrar gönderilmez ve hesap silinince bu e-posta da silinir.
            foreach (var to in recipients)
                notifications.Add(Notification.Email(c.Id, content.Type, to, content.EmailSubject, content.EmailText, content.EmailHtml));
            sent++;
        }
        if (sent > 0) await unitOfWork.SaveChangesAsync(ct);
        return sent;
    }
}
