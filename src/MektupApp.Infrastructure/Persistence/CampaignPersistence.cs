using MektupApp.Domain.Campaigns;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class CampaignConfiguration : IEntityTypeConfiguration<Campaign>
{
    public void Configure(EntityTypeBuilder<Campaign> b)
    {
        b.ToTable("Campaigns");
        b.HasKey(c => c.Id);
        b.Ignore(c => c.DomainEvents);

        b.Property(c => c.Title).HasMaxLength(Campaign.TitleMax).IsRequired();
        b.Property(c => c.Slug).HasMaxLength(Slug.MaxLength).IsRequired();
        b.HasIndex(c => c.Slug).IsUnique();
        b.Property(c => c.Summary).HasMaxLength(Campaign.SummaryMax).IsRequired();
        b.Property(c => c.DescriptionMarkdown); // nvarchar(max)
        b.Property(c => c.BadgeText).HasMaxLength(Campaign.BadgeMax);
        b.Property(c => c.CouponCode).HasMaxLength(Campaign.CouponMax);
        b.Property(c => c.DiscountType).HasConversion<string>().HasMaxLength(20);
        b.Property(c => c.DiscountValue).HasPrecision(10, 2);
        b.Property(c => c.MinOrderAmount).HasPrecision(10, 2);
        b.Property(c => c.Audience).HasConversion<string>().HasMaxLength(20);
        b.Property(c => c.CoverImageKey).HasMaxLength(300);
        b.Ignore(c => c.IsPrivate);
        b.HasIndex(c => new { c.IsPublished, c.StartDate, c.EndDate });
        b.HasIndex(c => c.TargetCustomerId).HasFilter("[TargetCustomerId] IS NOT NULL");
    }
}

internal sealed class CampaignRepository(AppDbContext db) : ICampaignRepository
{
    public Task<Campaign?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.Set<Campaign>().FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Campaign?> GetBySlugAsync(string slug, CancellationToken ct = default) =>
        db.Set<Campaign>().FirstOrDefaultAsync(c => c.Slug == slug, ct);

    public Task<bool> SlugExistsAsync(string slug, Guid? exceptId, CancellationToken ct = default) =>
        db.Set<Campaign>().AnyAsync(c => c.Slug == slug && (exceptId == null || c.Id != exceptId), ct);

    public async Task<IReadOnlyList<Campaign>> ListCurrentAsync(DateOnly today, CancellationToken ct = default) =>
        await db.Set<Campaign>().AsNoTracking()
            .Where(c => c.IsPublished && (c.EndDate == null || c.EndDate >= today))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Campaign>> ListEndedAsync(DateOnly today, int maxCount, CancellationToken ct = default) =>
        await db.Set<Campaign>().AsNoTracking()
            .Where(c => c.IsPublished && c.EndDate != null && c.EndDate < today)
            .OrderByDescending(c => c.EndDate)
            .Take(maxCount)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Campaign>> ListAllAsync(CancellationToken ct = default) =>
        await db.Set<Campaign>().AsNoTracking().OrderBy(c => c.SortOrder).ThenByDescending(c => c.StartDate).ToListAsync(ct);

    public async Task<IReadOnlyList<Campaign>> ListForCustomerAsync(Guid customerId, CancellationToken ct = default) =>
        await db.Set<Campaign>().AsNoTracking()
            .Where(c => c.TargetCustomerId == customerId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<CampaignUse>> ListUsesAsync(Guid customerId, CancellationToken ct = default)
    {
        // Üye daha önce hesabını silip yeniden açtıysa eski hesap(lar)ındaki kullanımlar da sayılır.
        var ids = new List<Guid> { customerId };
        for (var current = customerId; ids.Count <= 10;)
        {
            var previous = await db.Customers.AsNoTracking().Where(c => c.Id == current)
                .Select(c => c.PreviousCustomerId).FirstOrDefaultAsync(ct);
            if (previous is not { } prev || ids.Contains(prev)) break;
            ids.Add(prev);
            current = prev;
        }

        // İptal edilmemiş, kampanyalı ödenmiş mektuplar + sonucu beklenen kampanyalı ödeme denemeleri.
        var paid = await db.Letters.AsNoTracking()
            .Where(l => ids.Contains(l.CustomerId) && l.CampaignId != null && l.PaidAt != null && l.Status != LetterStatus.Cancelled)
            .Select(l => new { Id = l.CampaignId!.Value, At = l.PaidAt!.Value })
            .ToListAsync(ct);
        var pending = await db.Set<Payment>().AsNoTracking()
            .Where(p => ids.Contains(p.CustomerId) && p.CampaignId != null && p.Status == PaymentStatus.Pending)
            .Select(p => new { Id = p.CampaignId!.Value, At = p.CreatedAt })
            .ToListAsync(ct);
        return paid.Concat(pending).Select(x => new CampaignUse(x.Id, DateOnly.FromDateTime(x.At.ToTurkeyTime()))).ToList();
    }

    public void Add(Campaign campaign) => db.Set<Campaign>().Add(campaign);

    public void Remove(Campaign campaign) => db.Set<Campaign>().Remove(campaign);
}
