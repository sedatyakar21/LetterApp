using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

/// <summary>Doğum günü hatırlatmasındaki üye.</summary>
public sealed record BirthdayCustomer(Guid Id, string FullName, string Email, string Phone, DateOnly BirthDate)
{
    /// <summary>Doğum gününde gireceği yaş (doğum yılı makul değilse null).</summary>
    public int? AgeOn(DateOnly birthday)
    {
        var age = birthday.Year - BirthDate.Year;
        return age is > 0 and < 120 ? age : null;
    }
}

/// <summary>Doğum günü hatırlatmasının okuma sorguları.</summary>
public interface IBirthdayReminderStore
{
    /// <summary>
    /// Bu gün ve ayda doğan aktif, onaylı, silinmemiş üyeler; <paramref name="includeLeapDay"/> ise 29 Şubat doğumlular da
    /// (artık olmayan yılda doğum günleri 28 Şubat'ta kutlanır).
    /// </summary>
    Task<IReadOnlyList<BirthdayCustomer>> ListByBirthdayAsync(int month, int day, bool includeLeapDay, CancellationToken ct = default);

    /// <summary>Bu andan sonra doğum günü hatırlatması kuyruğa eklendi mi (günde bir kez gönderilsin diye).</summary>
    Task<bool> ReminderQueuedSinceAsync(DateTime sinceUtc, CancellationToken ct = default);
}

/// <summary>
/// Doğum günü hatırlatması: her gün <see cref="NotificationSettings.BirthdayReminderHour"/>'dan (Türkiye saatiyle) sonra,
/// ertesi gün doğum günü olan üyeler tek e-postada yöneticilere bildirilir. Doğum günü olan yoksa e-posta gitmez.
/// Yönetim → Bildirimler'deki "Yönetici bildirimleri" ayarından açılıp kapatılır.
/// </summary>
public sealed class BirthdayReminder(
    NotificationService service,
    INotificationRepository notifications,
    IBirthdayReminderStore store,
    NotificationTemplates templates,
    IUnitOfWork unitOfWork)
{
    /// <returns>Bildirilen üye sayısı (gönderilmediyse 0).</returns>
    public async Task<int> SendDueAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var local = TurkeyTime.FromUtc(nowUtc);
        var settings = await service.GetSettingsAsync(ct);
        if (local.Hour < settings.BirthdayReminderHour) return 0;

        var recipients = settings.AdminRecipients(NotificationType.AdminBirthdayReminder);
        if (recipients.Count == 0) return 0;

        var todayStartUtc = TurkeyTime.ToUtc(local.Date);
        if (await store.ReminderQueuedSinceAsync(todayStartUtc, ct)) return 0;

        var tomorrow = DateOnly.FromDateTime(local.Date.AddDays(1));
        var leapDayToo = tomorrow is { Month: 2, Day: 28 } && !DateTime.IsLeapYear(tomorrow.Year);
        var people = await store.ListByBirthdayAsync(tomorrow.Month, tomorrow.Day, leapDayToo, ct);
        if (people.Count == 0) return 0;

        var content = templates.AdminBirthdayReminder(tomorrow, people);
        foreach (var to in recipients)
            notifications.Add(Notification.Email(null, content.Type, to, content.EmailSubject, content.EmailText, content.EmailHtml));
        await unitOfWork.SaveChangesAsync(ct);
        return people.Count;
    }
}
