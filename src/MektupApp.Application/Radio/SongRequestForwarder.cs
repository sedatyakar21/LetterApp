using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Notifications;
using MektupApp.Domain.Radio;

namespace MektupApp.Application.Radio;

/// <summary>
/// Zamanı gelen istek parçaları radyoya iletir (arka plan servisi birkaç dakikada bir çağırır).
/// <list type="bullet">
/// <item>WhatsApp istek parça şablonu tanımlıysa radyonun WhatsApp numarasına gönderilir; yöneticilere bir kopya e-posta gider.</item>
/// <item>Tanımlı değilse istek yöneticilere e-postayla iletilir (radyoya elle iletmeleri için).</item>
/// <item>Geçici WhatsApp hatasında yayın saatine kadar yeniden denenir; kalıcı hatada ya da yayın saati geçtiyse
/// istek "İletilemedi" olur ve yöneticilere uyarı gider.</item>
/// </list>
/// Yalnızca yönetimde onaylanmış istekler iletilir; yayın saatine kadar onaylanmayan istek "İletilemedi" olur.
/// Ödemesi alınmamış (havale bekleyen) ya da iptal edilen siparişlerin istekleri iletilmez.
/// </summary>
public sealed class SongRequestForwarder(
    ISongRequestStore store,
    IRadioStationRepository radios,
    IWhatsAppSender whatsApp,
    NotificationService notificationService,
    INotificationRepository notifications,
    NotificationTemplates templates,
    IUnitOfWork unitOfWork)
{
    public const string ViaWhatsApp = "WhatsApp ile radyoya iletildi.";
    public const string ViaEmail = "WhatsApp gönderimi kapalı: istek yöneticilere e-postayla iletildi, radyoya elle iletilmeli.";
    public const string NotApproved = "Yayın saatine kadar yönetimde onaylanmadı; radyoya iletilmedi.";
    public const string AirTimePassed = "Yayın saati geçti (ödeme yayından sonra onaylandı ya da gönderim başarısız oldu).";

    /// <returns>İşlenen (iletilen ya da iletilemeyen) istek sayısı.</returns>
    public async Task<int> SendDueAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var due = (await store.ListDueAsync(nowUtc, 20, ct))
            .Where(l => l.IsSongRequestDue(nowUtc) || l.IsSongRequestExpiredUnapproved(nowUtc)).ToList();
        if (due.Count == 0) return 0;

        var admins = (await notificationService.GetSettingsAsync(ct)).AdminRecipients(NotificationType.AdminSongRequest);
        var processed = 0;
        foreach (var letter in due)
        {
            var r = letter.SongRequest!;
            var radio = await radios.GetAsync(r.RadioId, ct);
            var phone = radio?.WhatsAppPhone ?? "";
            var message = new SongRequestMessage(radio?.Name ?? r.RadioName, r.SongText, letter.SenderName, letter.Recipient.FullName,
                r.Message, r.AirAt, r.ProgramName);

            if (letter.SongRequestStatus == SongRequestStatus.Pending)
            {
                Fail(letter, message, phone, NotApproved, admins);
                processed++;
                continue;
            }
            if (nowUtc >= r.AirAt)
            {
                Fail(letter, message, phone, AirTimePassed, admins);
                processed++;
                continue;
            }

            if (whatsApp.CanSendSongRequests && phone.Length > 0)
            {
                var result = await whatsApp.SendSongRequestAsync(phone, message, ct);
                if (result.Success)
                {
                    letter.MarkSongRequestForwarded(ViaWhatsApp);
                    Notify(letter, message, phone, ViaWhatsApp, null, admins);
                    processed++;
                }
                else if (result.Permanent)
                {
                    Fail(letter, message, phone, result.Error ?? "WhatsApp gönderimi başarısız.", admins);
                    processed++;
                }
                else
                {
                    letter.NoteSongRequestRetry("Yeniden denenecek: " + result.Error);
                }
                continue;
            }

            // WhatsApp kapalı: yöneticiler e-postayla alır; alıcı yoksa istek kimseye ulaşmaz.
            if (admins.Count == 0)
            {
                Fail(letter, message, phone, "WhatsApp gönderimi kapalı ve yönetici bildirim e-postası tanımlı değil.", admins);
            }
            else
            {
                letter.MarkSongRequestForwarded(ViaEmail);
                Notify(letter, message, phone, ViaEmail, null, admins);
            }
            processed++;
        }
        await unitOfWork.SaveChangesAsync(ct);
        return processed;
    }

    private void Fail(Letter letter, SongRequestMessage message, string phone, string reason, IReadOnlyList<string> admins)
    {
        letter.MarkSongRequestFailed(reason);
        Notify(letter, message, phone, null, reason, admins);
    }

    private void Notify(Letter letter, SongRequestMessage message, string phone, string? status, string? failReason, IReadOnlyList<string> admins)
    {
        if (admins.Count == 0) return;
        var content = templates.AdminSongRequest(message, phone, letter.OrderNo, letter.Id, status, failReason);
        foreach (var to in admins)
            notifications.Add(Notification.Email(null, content.Type, to, content.EmailSubject, content.EmailText, content.EmailHtml));
    }
}
