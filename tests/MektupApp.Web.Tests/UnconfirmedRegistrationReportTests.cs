using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Notifications;

namespace MektupApp.Web.Tests;

public class UnconfirmedRegistrationReportTests
{
    private static readonly DateTime Now = TurkeyTime.ToUtc(new DateTime(2026, 12, 4, 9, 10, 0)); // Türkiye 09:10

    private static (UnconfirmedRegistrationReport Report, Notifications Store, Customers People) Create(int people)
    {
        var store = new Notifications();
        var customers = new Customers(Enumerable.Range(1, people).Select(i =>
            Customer.Register($"Deneme Üye{i}", new Email($"uye{i}@example.test"), new PhoneNumber($"0555{i:0000000}"), "hash")).ToList());
        var uow = new UnitOfWork();
        var templates = new NotificationTemplates(new NotificationOptions { SiteUrl = "https://bimektubum.com" });
        var report = new UnconfirmedRegistrationReport(new NotificationService(store, customers, new FakePushDevices(), uow), store, customers, templates, uow);
        return (report, store, customers);
    }

    [Fact]
    public async Task Sends_one_email_per_admin_for_the_last_24_hours_and_only_once()
    {
        var (report, store, customers) = Create(2);
        store.Settings.UpdateAdmin("a@ornek.com, b@ornek.com", NotificationType.AdminUnconfirmedDaily, 9);

        Assert.Equal(2, await report.SendDueAsync(Now));
        Assert.Equal((TurkeyTime.ToUtc(new DateTime(2026, 12, 3, 9, 0, 0)), TurkeyTime.ToUtc(new DateTime(2026, 12, 4, 9, 0, 0))), customers.AskedRange);
        Assert.Equal(["a@ornek.com", "b@ornek.com"], store.Added.Select(n => n.Recipient));
        var mail = store.Added[0];
        Assert.Equal(NotificationType.AdminUnconfirmedDaily, mail.Type);
        Assert.Contains("2 kişi", mail.Subject);
        Assert.Contains("uye1@example.test", mail.Body);
        Assert.Contains("0555 000 00 02", mail.Body);
        Assert.Contains("/yonetim/customers?onaysiz=true", mail.HtmlBody);

        // Aynı aralık ikinci kez raporlanmaz (arka plan servisi 5 dakikada bir sorar).
        Assert.Null(await report.SendDueAsync(Now.AddMinutes(5)));
        Assert.Equal(2, store.Added.Count);
    }

    [Fact]
    public async Task Nothing_is_sent_when_nobody_is_waiting_or_report_is_off()
    {
        var (empty, emptyStore, _) = Create(0);
        Assert.Equal(0, await empty.SendDueAsync(Now));
        Assert.Empty(emptyStore.Added);

        var (off, offStore, _) = Create(3);
        offStore.Settings.UpdateAdmin("a@ornek.com", NotificationType.AdminNewOrder);
        Assert.Null(await off.SendDueAsync(Now));
        Assert.Empty(offStore.Added);
    }

    [Fact]
    public async Task Long_lists_are_shortened_to_fit_the_email()
    {
        var (report, store, _) = Create(60);
        Assert.Equal(60, await report.SendDueAsync(Now));
        var body = Assert.Single(store.Added).Body;
        Assert.Contains("60 kişi", body);
        Assert.Contains("… ve 35 kişi daha", body);
        Assert.True(body.Length <= 4000);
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
        // Sahte kayıtlar "şimdi" oluşturulur; test saati aralık bitişinden sonra olduğundan eklenen her rapor sayılır.
        public Task<bool> ExistsSinceAsync(NotificationType type, DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult(Added.Any(n => n.Type == type));
        public void Add(Notification notification) => Added.Add(notification);
        public void AddSettings(NotificationSettings settings) { }
    }

    private sealed class Customers(List<Customer> unconfirmed) : ICustomerRepository
    {
        public (DateTime From, DateTime To) AskedRange { get; private set; }
        public Task<IReadOnlyList<Customer>> ListUnconfirmedRegisteredAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        {
            AskedRange = (fromUtc, toUtc);
            return Task.FromResult<IReadOnlyList<Customer>>(unconfirmed);
        }
        public Task<Customer?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult(unconfirmed.FirstOrDefault(c => c.Id == id));
        public Task<Customer?> GetByEmailAsync(Email email, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<Customer?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<bool> EmailExistsAsync(Email email, CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> PhoneExistsAsync(PhoneNumber phone, Guid? exceptCustomerId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<IReadOnlyList<Customer>> ListByPhoneAsync(PhoneNumber phone, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Customer>>([]);
        public Task<Customer?> GetByReferralCodeAsync(string referralCode, CancellationToken ct = default) => Task.FromResult<Customer?>(null);
        public Task<bool> ReferralCodeExistsAsync(string referralCode, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> CountReferredAsync(Guid referrerId, CancellationToken ct = default) => Task.FromResult(0);
        public void Add(Customer customer) => unconfirmed.Add(customer);
    }
}
