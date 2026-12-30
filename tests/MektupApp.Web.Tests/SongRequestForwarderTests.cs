using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Application.Radio;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Notifications;
using MektupApp.Domain.Radio;

namespace MektupApp.Web.Tests;

public class SongRequestForwarderTests
{
    private static readonly PostalAddress Address = new("Atatürk Cad. 1", "Kadıköy", "İstanbul", null);
    // Yayın 01.01.2027 14:30 Türkiye; iletim 1 saat önce.
    private static readonly DateTime Air = TurkeyTime.ToUtc(new DateTime(2027, 1, 1, 14, 30, 0));

    private static readonly RadioStation Radio = RadioStation.Create("Radyo Umut", "0555 123 45 67", 60,
        [new RadioProgram("Gece Kuşu", true, [new RadioSlot(DayOfWeek.Friday, new TimeOnly(14, 30))])], 10);

    private static Letter PaidLetter(bool paid = true, bool approved = true)
    {
        var l = Letter.CreateDraft(Guid.NewGuid(), "Ayşe", Address, new Recipient("Ali Veli", RecipientType.Standard, null, Address));
        l.WriteContent("Merhaba");
        l.SetSongRequest(new LetterSongRequest(Radio.Id, Radio.Name, "Gesi Bağları", "Neşet Ertaş", "Sevgilerle", Air, Radio.ForwardAtFor(Air), "Gece Kuşu"));
        if (paid) l.MarkPaid(new Money(290), PaymentMethod.Card, "REF");
        if (paid && approved) l.ApproveSongRequest("admin@ornek.com", Air.AddDays(-1));
        return l;
    }

    [Fact]
    public async Task Unapproved_request_waits_then_fails_at_air_time()
    {
        var letter = PaidLetter(approved: false);
        var (forwarder, store, whatsApp) = Create(letter, new WhatsApp(true, SendResult.Ok()));
        Assert.Equal(0, await forwarder.SendDueAsync(Air.AddMinutes(-30)));   // iletim zamanı geldi ama onay yok
        Assert.Equal(SongRequestStatus.Pending, letter.SongRequestStatus);
        Assert.Equal(1, await forwarder.SendDueAsync(Air));
        Assert.Equal(SongRequestStatus.Failed, letter.SongRequestStatus);
        Assert.Equal(SongRequestForwarder.NotApproved, letter.SongRequestNote);
        Assert.Empty(whatsApp.Sent);
        Assert.Single(store.Added);
    }

    private static (SongRequestForwarder Forwarder, Notifications Store, WhatsApp WhatsApp) Create(Letter letter, WhatsApp? whatsApp = null,
        string admins = "a@ornek.com")
    {
        var store = new Notifications();
        store.Settings.UpdateAdmin(admins, admins.Length == 0 ? NotificationType.None : NotificationType.AdminSongRequest);
        whatsApp ??= new WhatsApp(false, null);
        var uow = new UnitOfWork();
        var templates = new NotificationTemplates(new NotificationOptions { SiteUrl = "https://bimektubum.com" });
        var forwarder = new SongRequestForwarder(new Due([letter]), new Radios(), whatsApp,
            new NotificationService(store, null!, null!, uow), store, templates, uow);
        return (forwarder, store, whatsApp);
    }

    [Fact]
    public async Task Without_whatsapp_template_admins_get_the_request_by_email()
    {
        var letter = PaidLetter();
        var (forwarder, store, _) = Create(letter);

        Assert.Equal(0, await forwarder.SendDueAsync(Air.AddMinutes(-61))); // iletim zamanı gelmedi
        Assert.Equal(1, await forwarder.SendDueAsync(Air.AddMinutes(-59)));

        Assert.Equal(SongRequestStatus.Forwarded, letter.SongRequestStatus);
        Assert.Equal(SongRequestForwarder.ViaEmail, letter.SongRequestNote);
        var mail = Assert.Single(store.Added);
        Assert.Equal(NotificationType.AdminSongRequest, mail.Type);
        Assert.Equal("a@ornek.com", mail.Recipient);
        Assert.Contains("Gesi Bağları – Neşet Ertaş", mail.Body);
        Assert.Contains("Radyo Umut – Gece Kuşu", mail.Body);
        Assert.Contains("Gece Kuşu programı", Assert.Single(letter.History, h => h.Note.Contains("📻")).Note);
        Assert.Contains("Sevgilerle", mail.Body);

        Assert.Equal(0, await forwarder.SendDueAsync(Air.AddMinutes(-30))); // ikinci kez iletilmez
    }

    [Fact]
    public async Task With_whatsapp_the_radio_gets_the_message()
    {
        var letter = PaidLetter();
        var (forwarder, store, whatsApp) = Create(letter, new WhatsApp(true, SendResult.Ok("wamid")));
        Assert.Equal(1, await forwarder.SendDueAsync(Air.AddMinutes(-50)));

        var (phone, message) = Assert.Single(whatsApp.Sent);
        Assert.Equal("5551234567", phone);
        Assert.Equal("Gesi Bağları – Neşet Ertaş", message.SongText);
        Assert.Equal("Ayşe", message.From);
        Assert.Equal("Ali Veli", message.To);
        Assert.Equal(SongRequestStatus.Forwarded, letter.SongRequestStatus);
        Assert.Equal(SongRequestForwarder.ViaWhatsApp, letter.SongRequestNote);
        Assert.Single(store.Added); // yöneticiye kopya
    }

    [Fact]
    public async Task Temporary_whatsapp_error_is_retried_permanent_one_fails()
    {
        var letter = PaidLetter();
        var (forwarder, store, _) = Create(letter, new WhatsApp(true, SendResult.Fail("zaman aşımı")));
        Assert.Equal(0, await forwarder.SendDueAsync(Air.AddMinutes(-50)));
        Assert.Equal(SongRequestStatus.Approved, letter.SongRequestStatus); // onaylı, yeniden denenecek
        Assert.Contains("zaman aşımı", letter.SongRequestNote);
        Assert.Empty(store.Added);

        var permanent = PaidLetter();
        var (f2, s2, _) = Create(permanent, new WhatsApp(true, SendResult.Fail("numara geçersiz", permanent: true)));
        Assert.Equal(1, await f2.SendDueAsync(Air.AddMinutes(-50)));
        Assert.Equal(SongRequestStatus.Failed, permanent.SongRequestStatus);
        Assert.Contains("iletilemedi", Assert.Single(s2.Added).Subject);
    }

    [Fact]
    public async Task Missed_air_time_fails_and_unpaid_orders_wait()
    {
        var late = PaidLetter();
        var (forwarder, store, _) = Create(late);
        Assert.Equal(1, await forwarder.SendDueAsync(Air.AddMinutes(5)));
        Assert.Equal(SongRequestStatus.Failed, late.SongRequestStatus);
        Assert.Equal(SongRequestForwarder.AirTimePassed, late.SongRequestNote);
        Assert.Single(store.Added);

        var unpaid = PaidLetter(paid: false);
        var (f2, s2, _) = Create(unpaid);
        Assert.Equal(0, await f2.SendDueAsync(Air.AddMinutes(-30)));
        Assert.Equal(SongRequestStatus.Pending, unpaid.SongRequestStatus);
        Assert.Empty(s2.Added);
    }

    [Fact]
    public async Task Without_whatsapp_and_admin_recipients_the_request_fails()
    {
        var letter = PaidLetter();
        var (forwarder, store, _) = Create(letter, admins: "");
        Assert.Equal(1, await forwarder.SendDueAsync(Air.AddMinutes(-30)));
        Assert.Equal(SongRequestStatus.Failed, letter.SongRequestStatus);
        Assert.Empty(store.Added);
    }

    private sealed class WhatsApp(bool canSend, SendResult? result) : IWhatsAppSender
    {
        public List<(string Phone, SongRequestMessage Message)> Sent { get; } = [];
        public bool IsSimulation => !canSend;
        public string ProviderName => "Test";
        public bool CanSendSongRequests => canSend;
        public Task<SendResult> SendCodeAsync(string phoneNumber, string code, CancellationToken ct = default) => Task.FromResult(SendResult.Ok());
        public Task<SendResult> SendSongRequestAsync(string phoneNumber, SongRequestMessage message, CancellationToken ct = default)
        {
            Sent.Add((phoneNumber, message));
            return Task.FromResult(result!);
        }
    }

    private sealed class Due(List<Letter> letters) : ISongRequestStore
    {
        public Task<IReadOnlyList<Letter>> ListDueAsync(DateTime nowUtc, int maxCount, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Letter>>(letters.Where(l => l.IsSongRequestDue(nowUtc) || l.IsSongRequestExpiredUnapproved(nowUtc)).ToList());
        public Task<IReadOnlyList<SongRequestRowDto>> ListForAdminAsync(SongRequestQueue queue, DateTime nowUtc, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SongRequestRowDto>>([]);
        public Task<int> CountAwaitingApprovalAsync(DateTime nowUtc, CancellationToken ct = default) => Task.FromResult(0);
        public Task<IReadOnlyList<SongSuggestionDto>> SuggestAsync(string term, int maxCount, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SongSuggestionDto>>([]);
    }

    private sealed class Radios : IRadioStationRepository
    {
        public Task<IReadOnlyList<RadioStation>> ListAsync(bool activeOnly, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RadioStation>>([Radio]);
        public Task<RadioStation?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(id == Radio.Id ? Radio : null);
        public Task<bool> IsUsedAsync(Guid id, CancellationToken ct = default) => Task.FromResult(false);
        public void Add(RadioStation station) { }
        public void Remove(RadioStation station) { }
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
    }

    private sealed class Notifications : INotificationRepository
    {
        public NotificationSettings Settings { get; } = NotificationSettings.CreateDefault();
        public List<Notification> Added { get; } = [];
        public Task<Notification?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Added.FirstOrDefault(n => n.Id == id));
        public Task<IReadOnlyList<Notification>> ListDueAsync(DateTime now, int maxCount, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Notification>>([]);
        public Task<(IReadOnlyList<Notification> Items, int Total)> SearchAsync(NotificationChannel? channel, NotificationStatus? status,
            int page, int pageSize, CancellationToken ct = default) => Task.FromResult<(IReadOnlyList<Notification>, int)>((Added, Added.Count));
        public Task<NotificationSettings?> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult<NotificationSettings?>(Settings);
        public Task<bool> ExistsForCustomerAsync(NotificationType type, Guid customerId, CancellationToken ct = default) => Task.FromResult(false);
        public void Add(Notification notification) => Added.Add(notification);
        public void AddSettings(NotificationSettings settings) { }
    }
}
