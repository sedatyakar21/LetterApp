using MektupApp.Application.Radio;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Radio;
using Microsoft.EntityFrameworkCore;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class RadioStationRepository(AppDbContext db) : IRadioStationRepository
{
    private DbSet<RadioStation> Set => db.Set<RadioStation>();

    public async Task<IReadOnlyList<RadioStation>> ListAsync(bool activeOnly, CancellationToken ct = default) =>
        await Set.Where(r => !activeOnly || r.IsActive).OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync(ct);

    public Task<RadioStation?> GetAsync(Guid id, CancellationToken ct = default) => Set.FirstOrDefaultAsync(r => r.Id == id, ct);

    public Task<bool> IsUsedAsync(Guid id, CancellationToken ct = default) =>
        db.Letters.IgnoreAutoIncludes()
            .AnyAsync(l => l.SongRequestStatus != SongRequestStatus.None && l.SongRequest!.RadioId == id, ct);

    public void Add(RadioStation station) => Set.Add(station);
    public void Remove(RadioStation station) => Set.Remove(station);
}

internal sealed class SongRequestStore(AppDbContext db) : ISongRequestStore
{
    private static readonly LetterStatus[] PaidStatuses =
        [LetterStatus.Paid, LetterStatus.InProduction, LetterStatus.Shipped, LetterStatus.Delivered];

    public async Task<IReadOnlyList<Letter>> ListDueAsync(DateTime nowUtc, int maxCount, CancellationToken ct = default) =>
        await db.Letters
            .Where(l => PaidStatuses.Contains(l.Status)
                        && ((l.SongRequestStatus == SongRequestStatus.Approved && l.SongRequest!.ForwardAt <= nowUtc)
                            || (l.SongRequestStatus == SongRequestStatus.Pending && l.SongRequest!.AirAt <= nowUtc)))
            .OrderBy(l => l.SongRequest!.ForwardAt)
            .Take(maxCount)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SongRequestRowDto>> ListForAdminAsync(SongRequestQueue queue, DateTime nowUtc, CancellationToken ct = default)
    {
        var paid = db.Letters.AsNoTracking().IgnoreAutoIncludes().Where(l => PaidStatuses.Contains(l.Status));
        var query = queue switch
        {
            SongRequestQueue.AwaitingApproval => paid.Where(l => l.SongRequestStatus == SongRequestStatus.Pending && l.SongRequest!.AirAt > nowUtc)
                .OrderBy(l => l.SongRequest!.AirAt),
            SongRequestQueue.Approved => paid.Where(l => l.SongRequestStatus == SongRequestStatus.Approved).OrderBy(l => l.SongRequest!.AirAt),
            _ => paid.Where(l => l.SongRequestStatus == SongRequestStatus.Forwarded || l.SongRequestStatus == SongRequestStatus.Failed
                                 || l.SongRequestStatus == SongRequestStatus.Rejected)
                .OrderByDescending(l => l.SongRequestProcessedAt)
        };
        var letters = await query.Take(200).ToListAsync(ct);
        return letters.Select(l => new SongRequestRowDto(l.Id, l.OrderNo, l.SenderName, l.Recipient.FullName,
            MektupApp.Application.Letters.SongRequestDto.From(l)!)).ToList();
    }

    public Task<int> CountAwaitingApprovalAsync(DateTime nowUtc, CancellationToken ct = default) =>
        db.Letters.CountAsync(l => PaidStatuses.Contains(l.Status) && l.SongRequestStatus == SongRequestStatus.Pending
                                   && l.SongRequest!.AirAt > nowUtc, ct);

    /// <summary>Yalnızca onaylanmış / iletilmiş istekler önerilir (taslaktaki ya da reddedilen yazımlar öneri listesine girmez).</summary>
    public async Task<IReadOnlyList<SongSuggestionDto>> SuggestAsync(string term, int maxCount, CancellationToken ct = default)
    {
        // Büyük / küçük harf ve Türkçe karakter duyarsız (yönetim aramasıyla aynı harmanlama).
        const string collation = "Latin1_General_100_CI_AI";
        var pattern = AdminQueries.LikePattern(term);
        var rows = await db.Letters.AsNoTracking().IgnoreAutoIncludes()
            .Where(l => (l.SongRequestStatus == SongRequestStatus.Approved || l.SongRequestStatus == SongRequestStatus.Forwarded)
                        && (EF.Functions.Like(EF.Functions.Collate(l.SongRequest!.Song, collation), pattern, "\\")
                            || EF.Functions.Like(EF.Functions.Collate(l.SongRequest!.Artist!, collation), pattern, "\\")))
            .GroupBy(l => new { l.SongRequest!.Song, l.SongRequest!.Artist })
            .Select(g => new { g.Key.Song, g.Key.Artist, Count = g.Count() })
            .OrderByDescending(x => x.Count).ThenBy(x => x.Song)
            .Take(maxCount)
            .ToListAsync(ct);
        return rows.Select(r => new SongSuggestionDto(r.Song, r.Artist)).ToList();
    }
}
