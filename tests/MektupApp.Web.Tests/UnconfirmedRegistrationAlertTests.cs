using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Notifications;

namespace MektupApp.Web.Tests;

public class UnconfirmedRegistrationAlertTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    private static (UnconfirmedRegistrationAlert Alert, Notifications Store, Customers People) Create(int people)
    {
        var store = new Notifications();
        var customers = new Customers(Enumerable.Range(1, people).Select(i =>
            Customer.Register($"Deneme Üye{i}", new Email($"uye{i}@example.test"), new PhoneNumber($"0555{i:0000000}"), "hash")).ToList());
        var uow = new UnitOfWork();
        var templates = new NotificationTemplates(new NotificationOptions { SiteUrl = "https://bimektubum.com" });
        var alert = new UnconfirmedRegistrationAlert(new NotificationService(store, customers, new FakePushDevices(), uow), store, customers, templates, uow);
        return (alert, store, customers);
    }

    [Fact]
    public async Task Each_unconfirmed_person_is_reported_once_to_every_admin_after_two_minutes()
    {
        var (alert, store, customers) = Create(2);
        store.Settings.UpdateAdmin("a@ornek.com, b@ornek.com", NotificationType.AdminUnconfirmedRegistration);

        Assert.Equal(2, await alert.SendDueAsync(Now));
        // 2 dakikadan eski, 1 saatten yeni kayıtlar sorulur.
        Assert.Equal((Now.AddHours(-1), Now.AddMinutes(-2)), customers.AskedRange);
        Assert.Equal(["a@ornek.com", "b@ornek.com", "a@ornek.com", "b@ornek.com"], store.Added.Select(n => n.Recipient));
        var mail = store.Added[0];
        Assert.Equal(NotificationType.AdminUnconfirmedRegistration, mail.Type);
        Assert.Equal(customers.All[0].Id, mail.CustomerId);
        Assert.Contains("Deneme Üye1", mail.Subject);
        Assert.Contains("uye1@example.test", mail.Body);
        Assert.Contains("0555 000 00 01", mail.Body);
        Assert.Contains($"/yonetim/customers/details/{customers.All[0].Id}", mail.HtmlBody);

        // Arka plan servisi 30 saniyede bir sorar: aynı kişi tekrar bildirilmez.
        Assert.Equal(0, await alert.SendDueAsync(Now.AddSeconds(30)));
        Assert.Equal(4, store.Added.Count);
    }

    [Fact]
    public async Task Nothing_is_sent_when_turned_off_or_without_admin_address()
    {
        var (off, offStore, _) = Create(3);
        offStore.Settings.UpdateAdmin("a@ornek.com", NotificationType.AdminNewOrder);
        Assert.Equal(0, await off.SendDueAsync(Now));
        Assert.Empty(offStore.Added);

        var (noAddress, noAddressStore, _) = Create(3);
        noAddressStore.Settings.UpdateAdmin("", NotificationType.AdminUnconfirmedRegistration);
        Assert.Equal(0, await noAddress.SendDueAsync(Now));
        Assert.Empty(noAddressStore.Added);
    }

    [Fact]
    public async Task Alert_is_on_by_default()
    {
        var (alert, store, _) = Create(1);
        Assert.Equal(1, await alert.SendDueAsync(Now));
        Assert.Equal("info@bimektubum.com", Assert.Single(store.Added).Recipient);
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
        public Task<bool> ExistsForCustomerAsync(NotificationType type, Guid customerId, CancellationToken ct = default) =>
            Task.FromResult(Added.Any(n => n.Type == type && n.CustomerId == customerId));
        public void Add(Notification notification) => Added.Add(notification);
        public void AddSettings(NotificationSettings settings) { }
    }

    private sealed class Customers(List<Customer> unconfirmed) : ICustomerRepository
    {
        public List<Customer> All => unconfirmed;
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
