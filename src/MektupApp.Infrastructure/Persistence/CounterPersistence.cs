using MektupApp.Domain.Counters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class LoveCounterConfiguration : IEntityTypeConfiguration<LoveCounter>
{
    public void Configure(EntityTypeBuilder<LoveCounter> b)
    {
        b.ToTable("LoveCounters");
        b.HasKey(c => c.Id);
        b.Ignore(c => c.DomainEvents);
        b.Property(c => c.Mode).HasConversion<string>().HasMaxLength(10);
        b.Property(c => c.TopText).HasMaxLength(LoveCounter.TextMax);
        b.Property(c => c.BottomText).HasMaxLength(LoveCounter.TextMax);
        b.Property(c => c.TopEmoji).HasMaxLength(LoveCounter.EmojiMax);
        b.Property(c => c.BottomEmoji).HasMaxLength(LoveCounter.EmojiMax);
        b.Property(c => c.ImageKey).HasMaxLength(300);
        b.HasIndex(c => c.CustomerId).IsUnique();               // üye başına bir sayaç
    }
}

internal sealed class LoveCounterRepository(AppDbContext db) : ILoveCounterRepository
{
    private DbSet<LoveCounter> Set => db.Set<LoveCounter>();

    public Task<LoveCounter?> GetByCustomerAsync(Guid customerId, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(c => c.CustomerId == customerId, ct);

    public void Add(LoveCounter counter) => Set.Add(counter);
    public void Remove(LoveCounter counter) => Set.Remove(counter);
}
