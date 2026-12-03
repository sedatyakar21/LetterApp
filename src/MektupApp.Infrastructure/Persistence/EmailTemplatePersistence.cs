using MektupApp.Application.Notifications;
using MektupApp.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class EmailTemplateConfiguration : IEntityTypeConfiguration<EmailTemplate>
{
    public void Configure(EntityTypeBuilder<EmailTemplate> b)
    {
        b.ToTable("EmailTemplates");
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Ignore(t => t.DomainEvents);
        b.Property(t => t.Key).HasConversion<string>().HasMaxLength(40);
        b.HasIndex(t => t.Key).IsUnique();
        b.Property(t => t.Subject).HasMaxLength(EmailTemplate.SubjectMax);
        b.Property(t => t.Heading).HasMaxLength(EmailTemplate.HeadingMax);
        b.Property(t => t.Body).HasMaxLength(EmailTemplate.BodyMax);
        b.Property(t => t.ButtonText).HasMaxLength(EmailTemplate.ButtonTextMax);
        b.Property(t => t.UpdatedBy).HasMaxLength(200);
    }
}

internal sealed class EmailTemplateRepository(AppDbContext db) : IEmailTemplateRepository
{
    public async Task<IReadOnlyList<EmailTemplate>> ListAsync(CancellationToken ct = default) =>
        await db.Set<EmailTemplate>().ToListAsync(ct);

    public Task<EmailTemplate?> GetAsync(EmailTemplateKey key, CancellationToken ct = default) =>
        db.Set<EmailTemplate>().FirstOrDefaultAsync(t => t.Key == key, ct);

    public void Add(EmailTemplate template) => db.Set<EmailTemplate>().Add(template);

    public void Remove(EmailTemplate template) => db.Set<EmailTemplate>().Remove(template);
}

/// <summary>
/// Düzenlenmiş şablonların bellekteki kopyası: e-posta oluşturmak her seferinde veritabanına gitmez.
/// İlk ihtiyaçta yüklenir; yönetimden kaydetme/varsayılana dönme <see cref="Invalidate"/> ile yeniden yükletir.
/// Okuma başarısız olursa (ör. veritabanı geçici olarak erişilemez) varsayılan metinler kullanılır.
/// </summary>
internal sealed class EmailTemplateOverrides(IServiceScopeFactory scopes, ILogger<EmailTemplateOverrides> logger) : IEmailTemplateOverrides
{
    private volatile IReadOnlyDictionary<EmailTemplateKey, EmailTemplateText>? _cache;
    private readonly object _lock = new();

    public EmailTemplateText? Find(EmailTemplateKey key) => Load().GetValueOrDefault(key);

    public void Invalidate() => _cache = null;

    private IReadOnlyDictionary<EmailTemplateKey, EmailTemplateText> Load()
    {
        var cache = _cache;
        if (cache is not null) return cache;
        lock (_lock)
        {
            if (_cache is not null) return _cache;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var rows = db.Set<EmailTemplate>().AsNoTracking().ToList();
                cache = rows.ToDictionary(t => t.Key, t => new EmailTemplateText(t.Subject, t.Heading, t.Body, t.ButtonText));
                _cache = cache;
                return cache;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "E-posta şablonları okunamadı; varsayılan metinler kullanılıyor.");
                return new Dictionary<EmailTemplateKey, EmailTemplateText>();
            }
        }
    }
}
