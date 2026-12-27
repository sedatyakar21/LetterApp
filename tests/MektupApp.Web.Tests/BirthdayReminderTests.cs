using MektupApp.Application.Abstractions;
using MektupApp.Application.Notifications;
using MektupApp.Domain.Notifications;

namespace MektupApp.Web.Tests;

public class BirthdayReminderTests
{
    // 27.12.2026 Türkiye saatiyle 09:30 (UTC+3).
    private static readonly DateTime Morning = new(2026, 12, 27, 6, 30, 0, DateTimeKind.Utc);

    private static BirthdayCustomer Person(string name, DateOnly birth) =>
        new(Guid.NewGuid(), name, $"{name.Split(' ')[0].ToLowerInvariant()}@example.test", "5551234567", birth);

    private static (BirthdayReminder Reminder, Notifications Store, Birthdays People) Create(params BirthdayCustomer[] people)
    {
        var store = new Notifications();
        var birthdays = new Birthdays(store, people.ToList());
        var templates = new NotificationTemplates(new NotificationOptions { SiteUrl = "https://bimektubum.com" });
        var uow = new UnitOfWork();
        var reminder = new BirthdayReminder(new NotificationService(store, null!, null!, uow), store, birthdays, templates, uow);
        return (reminder, store, birthdays);
    }

    [Fact]
    public async Task Tomorrows_birthdays_go_in_one_email_to_every_admin_once_a_day()
    {
        var (reminder, store, people) = Create(Person("Ayşe Demir", new(1996, 12, 28)), Person("Mehmet Kaya", new(1980, 12, 28)));
        store.Settings.UpdateAdmin("a@ornek.com, b@ornek.com", NotificationType.AdminBirthdayReminder);

        Assert.Equal(2, await reminder.SendDueAsync(Morning));
        Assert.Equal((12, 28, false), people.Asked);
        Assert.Equal(["a@ornek.com", "b@ornek.com"], store.Added.Select(n => n.Recipient));
        var mail = store.Added[0];
        Assert.Equal(NotificationType.AdminBirthdayReminder, mail.Type);
        Assert.Null(mail.CustomerId);
        Assert.Contains("2 üye", mail.Subject);
        Assert.Contains("28.12.2026", mail.Subject);
        Assert.Contains("Ayşe Demir – 30 yaşına giriyor – 0555 123 45 67 – ayşe@example.test", mail.Body);
        Assert.Contains("Mehmet Kaya – 46 yaşına giriyor", mail.Body);
        Assert.Contains("/yonetim/customers", mail.HtmlBody);

        // Arka plan servisi gün içinde tekrar sorar: aynı gün ikinci e-posta gitmez.
        Assert.Equal(0, await reminder.SendDueAsync(Morning.AddHours(3)));
        Assert.Equal(2, store.Added.Count);
    }

    [Fact]
    public async Task Nothing_before_nine_without_birthdays_or_when_turned_off()
    {
        var (early, earlyStore, _) = Create(Person("Ayşe Demir", new(1996, 12, 28)));
        Assert.Equal(0, await early.SendDueAsync(Morning.AddHours(-1))); // 08:30
        Assert.Empty(earlyStore.Added);

        var (none, noneStore, _) = Create();
        Assert.Equal(0, await none.SendDueAsync(Morning));
        Assert.Empty(noneStore.Added);

        var (off, offStore, _) = Create(Person("Ayşe Demir", new(1996, 12, 28)));
        offStore.Settings.UpdateAdmin("a@ornek.com", NotificationType.AdminNewOrder);
        Assert.Equal(0, await off.SendDueAsync(Morning));
        Assert.Empty(offStore.Added);
    }

    [Fact]
    public async Task Send_hour_can_be_changed_and_is_validated()
    {
        var (reminder, store, _) = Create(Person("Ayşe Demir", new(1996, 12, 28)));
        Assert.Equal(NotificationSettings.DefaultBirthdayReminderHour, store.Settings.BirthdayReminderHour);
        store.Settings.UpdateAdmin("a@ornek.com", NotificationType.AdminBirthdayReminder, 14);

        Assert.Equal(0, await reminder.SendDueAsync(Morning));            // 09:30 < 14:00
        Assert.Equal(0, await reminder.SendDueAsync(Morning.AddHours(4))); // 13:30
        Assert.Equal(1, await reminder.SendDueAsync(Morning.AddHours(5))); // 14:30
        Assert.Single(store.Added);

        // Saat verilmezse değişmez; aralık dışı reddedilir.
        store.Settings.UpdateAdmin("a@ornek.com", NotificationType.AdminBirthdayReminder);
        Assert.Equal(14, store.Settings.BirthdayReminderHour);
        Assert.Throws<MektupApp.Domain.Common.DomainException>(() =>
            store.Settings.UpdateAdmin("a@ornek.com", NotificationType.AdminBirthdayReminder, 24));
    }

    [Fact]
    public async Task Reminder_is_on_by_default()
    {
        var (reminder, store, _) = Create(Person("Ayşe Demir", new(1996, 12, 28)));
        Assert.Equal(1, await reminder.SendDueAsync(Morning));
        Assert.Equal("info@bimektubum.com", Assert.Single(store.Added).Recipient);
    }

    [Fact]
    public async Task Leap_day_birthdays_are_reminded_on_feb_27_in_common_years()
    {
        var (reminder, _, people) = Create(Person("Ali Veli", new(2000, 2, 29)));
        // 27.02.2027 09:30 Türkiye: yarın 28 Şubat, 2027 artık yıl değil.
        await reminder.SendDueAsync(new DateTime(2027, 2, 27, 6, 30, 0, DateTimeKind.Utc));
        Assert.Equal((2, 28, true), people.Asked);

        var (leap, _, leapPeople) = Create(Person("Ali Veli", new(2000, 2, 29)));
        await leap.SendDueAsync(new DateTime(2028, 2, 27, 6, 30, 0, DateTimeKind.Utc));
        Assert.Equal((2, 28, false), leapPeople.Asked);
    }

    [Fact]
    public void Age_is_left_out_when_birth_year_is_not_sensible() =>
        Assert.Null(Person("X Y", new(2026, 12, 28)).AgeOn(new DateOnly(2026, 12, 28)));

    private sealed class UnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
    }

    private sealed class Birthdays(Notifications store, List<BirthdayCustomer> people) : IBirthdayReminderStore
    {
        public (int Month, int Day, bool LeapDay) Asked { get; private set; }
        public Task<IReadOnlyList<BirthdayCustomer>> ListByBirthdayAsync(int month, int day, bool includeLeapDay, CancellationToken ct = default)
        {
            Asked = (month, day, includeLeapDay);
            return Task.FromResult<IReadOnlyList<BirthdayCustomer>>(people);
        }
        public Task<bool> ReminderQueuedSinceAsync(DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult(store.Added.Any(n => n.Type == NotificationType.AdminBirthdayReminder && n.CreatedAt >= sinceUtc));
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
