using MektupApp.Application.Abstractions;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

/// <summary>
/// Günlük yönetici raporu: son 24 saatte kayıt formunu doldurup onay kodunu girmeyen kişiler. Yönetim → Bildirimler'deki
/// "Yönetici bildirimleri" ayarından açılır; gönderim saati de oradan seçilir. Her aralık için en fazla bir kez gönderilir;
/// listede kimse yoksa e-posta gönderilmez. Arka plan servisi düzenli aralıklarla <see cref="SendDueAsync"/>'i çağırır.
/// </summary>
public sealed class UnconfirmedRegistrationReport(
    NotificationService service,
    INotificationRepository notifications,
    ICustomerRepository customers,
    NotificationTemplates templates,
    IUnitOfWork unitOfWork)
{
    /// <summary>E-posta metni 4000 karakter sınırını aşmasın diye listede gösterilen en fazla kişi (fazlası "… ve N kişi daha").</summary>
    public const int MaxListed = 25;

    /// <returns>
    /// Gönderim saati gelmiş ve henüz raporlanmamış aralık varsa raporlanan kişi sayısı (0 = kimse yok);
    /// rapor kapalıysa, alıcı yoksa ya da bu aralık zaten raporlandıysa null.
    /// </returns>
    public async Task<int?> SendDueAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var settings = await service.GetSettingsAsync(ct);
        var recipients = settings.AdminRecipients(NotificationType.AdminUnconfirmedDaily);
        if (recipients.Count == 0) return null;

        var (fromUtc, toUtc) = settings.LatestUnconfirmedReportWindow(nowUtc);
        if (await notifications.ExistsSinceAsync(NotificationType.AdminUnconfirmedDaily, toUtc, ct)) return null;

        var people = await customers.ListUnconfirmedRegisteredAsync(fromUtc, toUtc, ct);
        if (people.Count == 0) return 0;

        var content = templates.AdminUnconfirmedDaily(fromUtc, toUtc, people.Count,
            people.Take(MaxListed).Select(c => (c.FullName, c.Email.Value, c.Phone.Value, c.CreatedAt)).ToList());
        foreach (var to in recipients)
            notifications.Add(Notification.Email(null, content.Type, to, content.EmailSubject, content.EmailText, content.EmailHtml));
        await unitOfWork.SaveChangesAsync(ct);
        return people.Count;
    }
}
