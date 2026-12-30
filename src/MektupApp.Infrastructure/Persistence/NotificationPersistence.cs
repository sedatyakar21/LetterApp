using MektupApp.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.HasKey(n => n.Id);
        b.Ignore(n => n.DomainEvents);
        b.Property(n => n.Channel).HasConversion<string>().HasMaxLength(10);
        b.Property(n => n.Type).HasConversion<string>().HasMaxLength(40);
        b.Property(n => n.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(n => n.Recipient).HasMaxLength(Notification.RecipientMax).IsRequired();
        b.Property(n => n.Subject).HasMaxLength(200);
        b.Property(n => n.Body).HasMaxLength(4000).IsRequired();
        b.Property(n => n.HtmlBody);                          // nvarchar(max)
        b.Property(n => n.PushData).HasMaxLength(Notification.PushDataMax);
        b.Property(n => n.LastError).HasMaxLength(500);
        b.Property(n => n.ProviderMessageId).HasMaxLength(100);
        b.HasIndex(n => new { n.Status, n.NextAttemptAt });   // gönderim kuyruğu
        b.HasIndex(n => n.CreatedAt);
        b.HasIndex(n => n.CustomerId);
    }
}

internal sealed class NotificationSettingsConfiguration : IEntityTypeConfiguration<NotificationSettings>
{
    public void Configure(EntityTypeBuilder<NotificationSettings> b)
    {
        b.ToTable("NotificationSettings");
        b.HasKey(s => s.Id);
        b.Ignore(s => s.DomainEvents);
        b.Property(s => s.SmsTypes).HasConversion<int>();   // bayrak toplamı
        b.Property(s => s.EmailTypes).HasConversion<int>();
        // Var olan kayıtta anlık bildirimler varsayılan olaylarla açık başlar (PushNotifications migration'ı doldurur).
        b.Property(s => s.PushTypes).HasConversion<int>();
        // Var olan kayıtta teslim bildirimi "önce anlık, yoksa WhatsApp" ile başlar (WhatsAppNotifications migration'ı).
        b.Property(s => s.WhatsAppTypes).HasConversion<int>();
        // Var olan kayıtta da yönetici bildirimleri açık başlar (AdminNotifications migration'ı doldurur).
        b.Property(s => s.AdminTypes).HasConversion<int>();
        b.Property(s => s.AdminEmails).HasMaxLength(500);
        // Var olan kayıtta 09:00 ile başlar (AdminBirthdayReminder migration'ı).
        b.Property(s => s.BirthdayReminderHour);
    }
}

internal sealed class NotificationRepository(AppDbContext db) : INotificationRepository
{
    private DbSet<Notification> Set => db.Set<Notification>();

    public Task<Notification?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(n => n.Id == id, ct);

    public async Task<IReadOnlyList<Notification>> ListDueAsync(DateTime now, int maxCount, CancellationToken ct = default) =>
        await Set.Where(n => n.Status == NotificationStatus.Pending && n.NextAttemptAt <= now)
            .OrderBy(n => n.NextAttemptAt)
            .Take(maxCount)
            .ToListAsync(ct);

    public async Task<(IReadOnlyList<Notification> Items, int Total)> SearchAsync(NotificationChannel? channel, NotificationStatus? status,
        int page, int pageSize, CancellationToken ct = default)
    {
        var q = Set.AsNoTracking()
            .Where(n => (channel == null || n.Channel == channel) && (status == null || n.Status == status));
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(n => n.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return (items, total);
    }

    public Task<NotificationSettings?> GetSettingsAsync(CancellationToken ct = default) =>
        db.Set<NotificationSettings>().FirstOrDefaultAsync(s => s.Id == NotificationSettings.SingletonId, ct);

    public Task<bool> ExistsForCustomerAsync(NotificationType type, Guid customerId, CancellationToken ct = default) =>
        Set.AnyAsync(n => n.Type == type && n.CustomerId == customerId, ct);

    public void Add(Notification notification) => Set.Add(notification);

    public void AddSettings(NotificationSettings settings) => db.Set<NotificationSettings>().Add(settings);
}

internal sealed class BirthdayReminderStore(AppDbContext db) : MektupApp.Application.Notifications.IBirthdayReminderStore
{
    public async Task<IReadOnlyList<MektupApp.Application.Notifications.BirthdayCustomer>> ListByBirthdayAsync(
        int month, int day, bool includeLeapDay, CancellationToken ct = default)
    {
        var rows = await db.Customers.AsNoTracking()
            .Where(c => c.BirthDate != null && c.DeletedAt == null && c.IsActive && c.EmailConfirmedAt != null
                && c.BirthDate.Value.Month == month
                && (c.BirthDate.Value.Day == day || (includeLeapDay && c.BirthDate.Value.Day == 29)))
            .OrderBy(c => c.FullName)
            .ToListAsync(ct);
        return rows.Select(c => new MektupApp.Application.Notifications.BirthdayCustomer(
            c.Id, c.FullName, c.Email.Value, c.Phone.Value, c.BirthDate!.Value)).ToList();
    }

    public Task<bool> ReminderQueuedSinceAsync(DateTime sinceUtc, CancellationToken ct = default) =>
        db.Set<Notification>().AnyAsync(n => n.Type == NotificationType.AdminBirthdayReminder && n.CreatedAt >= sinceUtc, ct);
}

internal sealed class PushDeviceConfiguration : IEntityTypeConfiguration<PushDevice>
{
    public void Configure(EntityTypeBuilder<PushDevice> b)
    {
        b.ToTable("PushDevices");
        b.HasKey(d => d.Id);
        b.Ignore(d => d.DomainEvents);
        b.Property(d => d.Token).HasMaxLength(PushDevice.TokenMax).IsRequired();
        b.Property(d => d.Platform).HasConversion<string>().HasMaxLength(10);
        b.Property(d => d.AppVersion).HasMaxLength(PushDevice.AppVersionMax);
        b.HasIndex(d => d.Token).IsUnique();                   // bir kimlik tek üyeye ait
        b.HasIndex(d => d.CustomerId);
    }
}

internal sealed class PushDeviceRepository(AppDbContext db) : IPushDeviceRepository
{
    private DbSet<PushDevice> Set => db.Set<PushDevice>();

    public Task<PushDevice?> GetByTokenAsync(string token, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(d => d.Token == token, ct);

    public async Task<IReadOnlyList<PushDevice>> ListByCustomerAsync(Guid customerId, CancellationToken ct = default) =>
        await Set.Where(d => d.CustomerId == customerId).OrderByDescending(d => d.LastSeenAt).ToListAsync(ct);

    public Task<int> CountAsync(CancellationToken ct = default) => Set.CountAsync(ct);

    private IQueryable<PushDevice> ActiveDevices =>
        Set.Where(d => db.Customers.Any(c => c.Id == d.CustomerId && c.IsActive));

    public async Task<IReadOnlyList<PushDevice>> ListForActiveCustomersAsync(IReadOnlyCollection<Guid>? customerIds,
        CancellationToken ct = default)
    {
        var query = ActiveDevices;
        if (customerIds is not null) query = query.Where(d => customerIds.Contains(d.CustomerId));
        return await query.OrderBy(d => d.CustomerId).ThenByDescending(d => d.LastSeenAt).ToListAsync(ct);
    }

    public async Task<(int Customers, int Devices)> CountActiveAsync(CancellationToken ct = default)
    {
        var devices = await ActiveDevices.CountAsync(ct);
        var customers = devices == 0 ? 0 : await ActiveDevices.Select(d => d.CustomerId).Distinct().CountAsync(ct);
        return (customers, devices);
    }

    public void Add(PushDevice device) => Set.Add(device);
    public void Remove(PushDevice device) => Set.Remove(device);
}

internal sealed class PushTemplateConfiguration : IEntityTypeConfiguration<PushTemplate>
{
    public void Configure(EntityTypeBuilder<PushTemplate> b)
    {
        b.ToTable("PushTemplates");
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Ignore(t => t.DomainEvents);
        b.Property(t => t.Name).HasMaxLength(PushTemplate.NameMax).IsRequired();
        b.HasIndex(t => t.Name).IsUnique();
        b.Property(t => t.Title).HasMaxLength(PushTemplate.TitleMax).IsRequired();
        b.Property(t => t.Body).HasMaxLength(PushTemplate.BodyMax).IsRequired();
        b.Property(t => t.Screen).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class PushTemplateRepository(AppDbContext db) : IPushTemplateRepository
{
    private DbSet<PushTemplate> Set => db.Set<PushTemplate>();

    public async Task<IReadOnlyList<PushTemplate>> ListAsync(CancellationToken ct = default) =>
        await Set.OrderBy(t => t.Name).ToListAsync(ct);

    public Task<PushTemplate?> GetAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(t => t.Id == id, ct);

    public Task<PushTemplate?> GetByNameAsync(string name, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(t => t.Name == name, ct);

    public void Add(PushTemplate template) => Set.Add(template);
    public void Remove(PushTemplate template) => Set.Remove(template);
}