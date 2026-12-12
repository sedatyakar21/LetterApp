using MektupApp.Domain.Seo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class SeoSettingsConfiguration : IEntityTypeConfiguration<SeoSettings>
{
    public void Configure(EntityTypeBuilder<SeoSettings> b)
    {
        b.ToTable("SeoSettings");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Ignore(s => s.DomainEvents);
        b.Property(s => s.SiteName).HasMaxLength(60).IsRequired();
        b.Property(s => s.DefaultDescription).HasMaxLength(SeoSettings.DescriptionMax).IsRequired();
        b.Property(s => s.Keywords).HasMaxLength(SeoSettings.KeywordsMax);
        b.Property(s => s.ShareImageKey).HasMaxLength(300);
        b.Property(s => s.GoogleVerification).HasMaxLength(SeoSettings.VerificationMax);
        b.Property(s => s.BingVerification).HasMaxLength(SeoSettings.VerificationMax);
        b.Property(s => s.YandexVerification).HasMaxLength(SeoSettings.VerificationMax);
        b.Property(s => s.UpdatedBy).HasMaxLength(200);
        b.Property(s => s.AppStoreUrl).HasMaxLength(SeoSettings.UrlMax);
        b.Property(s => s.PlayStoreUrl).HasMaxLength(SeoSettings.UrlMax);
        b.Property(s => s.SameDayNote).HasMaxLength(SeoSettings.SameDayNoteMax);
        b.Ignore(s => s.SameDayNoteText);
        b.Ignore(s => s.Cutoff);
        b.Property(s => s.AndroidLatestVersion).HasMaxLength(SeoSettings.AppVersionMax);
        b.Property(s => s.AndroidMinVersion).HasMaxLength(SeoSettings.AppVersionMax);
        b.Property(s => s.IosLatestVersion).HasMaxLength(SeoSettings.AppVersionMax);
        b.Property(s => s.IosMinVersion).HasMaxLength(SeoSettings.AppVersionMax);
        b.Property(s => s.AppUpdateMessage).HasMaxLength(SeoSettings.AppUpdateMessageMax);
        b.Ignore(s => s.AppUpdateMessageText);
        b.ComplexProperty(s => s.Social, p =>
        {
            p.Property(x => x.Instagram).HasColumnName("Instagram").HasMaxLength(SeoSettings.UrlMax);
            p.Property(x => x.Facebook).HasColumnName("Facebook").HasMaxLength(SeoSettings.UrlMax);
            p.Property(x => x.X).HasColumnName("X").HasMaxLength(SeoSettings.UrlMax);
            p.Property(x => x.YouTube).HasColumnName("YouTube").HasMaxLength(SeoSettings.UrlMax);
            p.Property(x => x.TikTok).HasColumnName("TikTok").HasMaxLength(SeoSettings.UrlMax);
            p.Property(x => x.LinkedIn).HasColumnName("LinkedIn").HasMaxLength(SeoSettings.UrlMax);
        });
        // Sayfa başlıkları tek JSON sütununda (az sayıda, hep birlikte okunur / yazılır).
        b.OwnsMany(s => s.PageOverrides, p =>
        {
            p.ToJson("Pages");
            p.Property(x => x.Key).HasMaxLength(60);
        });
        b.Navigation(s => s.PageOverrides).HasField("_pages").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SeoSettingsRepository(AppDbContext db) : ISeoSettingsRepository
{
    public Task<SeoSettings?> GetAsync(CancellationToken ct = default) =>
        db.Set<SeoSettings>().FirstOrDefaultAsync(s => s.Id == SeoSettings.SingletonId, ct);

    public void Add(SeoSettings settings) => db.Set<SeoSettings>().Add(settings);
}
