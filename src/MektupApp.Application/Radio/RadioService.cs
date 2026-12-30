using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Radio;

namespace MektupApp.Application.Radio;

public sealed record RadioDto(Guid Id, string Name, string WhatsAppPhone, bool IsActive, int SortOrder, int ForwardLeadMinutes,
    IReadOnlyList<RadioProgram> Programs, bool IsUsed)
{
    /// <summary>Programın gün gün saatleri (Pazartesi'den başlayarak; saati olmayan günler dahil).</summary>
    public static IReadOnlyList<(DayOfWeek Day, IReadOnlyList<TimeOnly> Times)> Week(RadioProgram p) =>
        RadioService.WeekDays.Select(d => (d, (IReadOnlyList<TimeOnly>)p.Slots.Where(s => s.Day == d).Select(s => s.Time).ToList())).ToList();
}

public sealed record SaveRadioCommand(string Name, string WhatsAppPhone, int ForwardLeadMinutes, IReadOnlyList<RadioProgram> Programs,
    int SortOrder, bool IsActive);

/// <summary>Müşteriye sunulan radyo ve istek alan programların yaklaşan yayınları.</summary>
public sealed record RadioOptionDto(Guid Id, string Name, IReadOnlyList<RadioAirTime> AirTimes);

/// <summary>Yönetim → İstek Parçalar sekmeleri.</summary>
public enum SongRequestQueue { AwaitingApproval, Approved, Processed }

public sealed record SongRequestRowDto(Guid LetterId, string OrderNo, string SenderName, string RecipientName,
    MektupApp.Application.Letters.SongRequestDto Request);

/// <summary>Önceki isteklerden şarkı önerisi.</summary>
public sealed record SongSuggestionDto(string Song, string? Artist);

/// <summary>İstek parça okuma / iletim sorguları (Infrastructure).</summary>
public interface ISongRequestStore
{
    /// <summary>İletim zamanı gelmiş, iletilmeyi bekleyen ve ödemesi alınmış siparişlerin mektupları (değişiklik izlenir).</summary>
    Task<IReadOnlyList<Letter>> ListDueAsync(DateTime nowUtc, int maxCount, CancellationToken ct = default);
    /// <summary>Yönetim → İstek Parçalar listesi (ödenmiş siparişler).</summary>
    Task<IReadOnlyList<SongRequestRowDto>> ListForAdminAsync(SongRequestQueue queue, DateTime nowUtc, CancellationToken ct = default);
    /// <summary>Onay bekleyen (ödenmiş, yayın saati geçmemiş) istek sayısı.</summary>
    Task<int> CountAwaitingApprovalAsync(DateTime nowUtc, CancellationToken ct = default);
    /// <summary>Daha önce istenen şarkılardan, şarkı ya da sanatçı adında <paramref name="term"/> geçenler (en çok istenen önce).</summary>
    Task<IReadOnlyList<SongSuggestionDto>> SuggestAsync(string term, int maxCount, CancellationToken ct = default);
}

/// <summary>Yönetim → Radyolar: radyolar, yayın saatleri ve istek parça özelliğinin açık / kapalı olması.</summary>
public sealed class RadioService(IRadioStationRepository radios, IPricingSettingsRepository pricing, ISongRequestStore store,
    IUnitOfWork unitOfWork, PriceList defaults)
{
    public static readonly IReadOnlyList<DayOfWeek> WeekDays =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public async Task<IReadOnlyList<RadioDto>> ListAllAsync(CancellationToken ct = default)
    {
        var list = new List<RadioDto>();
        foreach (var r in await radios.ListAsync(activeOnly: false, ct))
            list.Add(ToDto(r, await radios.IsUsedAsync(r.Id, ct)));
        return list;
    }

    public async Task<RadioDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var r = await LoadAsync(id, ct);
        return ToDto(r, await radios.IsUsedAsync(id, ct));
    }

    public async Task<Guid> CreateAsync(SaveRadioCommand cmd, CancellationToken ct = default)
    {
        var r = RadioStation.Create(cmd.Name, cmd.WhatsAppPhone, cmd.ForwardLeadMinutes, cmd.Programs, cmd.SortOrder, cmd.IsActive);
        radios.Add(r);
        await unitOfWork.SaveChangesAsync(ct);
        return r.Id;
    }

    public async Task UpdateAsync(Guid id, SaveRadioCommand cmd, CancellationToken ct = default)
    {
        var r = await LoadAsync(id, ct);
        r.Update(cmd.Name, cmd.WhatsAppPhone, cmd.ForwardLeadMinutes, cmd.Programs, cmd.SortOrder, cmd.IsActive);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SetActiveAsync(Guid id, bool active, CancellationToken ct = default)
    {
        var r = await LoadAsync(id, ct);
        r.SetActive(active);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Hiç seçilmemiş radyo silinir; seçilmişse yalnızca kapatılabilir (siparişlerdeki istekler etkilenmesin).</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var r = await LoadAsync(id, ct);
        if (await radios.IsUsedAsync(id, ct))
            throw new AppException("Bu radyo siparişlerde seçilmiş; silinemez. Müşterilere göstermemek için kapatın.");
        radios.Remove(r);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<bool> IsFeatureEnabledAsync(CancellationToken ct = default) =>
        ((await pricing.GetAsync(ct))?.Prices ?? defaults).SongRequestEnabled;

    public async Task SetFeatureEnabledAsync(bool enabled, string updatedBy, CancellationToken ct = default)
    {
        var s = await pricing.GetAsync(ct);
        if (s is null)
        {
            s = PricingSettings.Create(defaults);
            pricing.Add(s);
        }
        s.SetSongRequestEnabled(enabled, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Ekstralar adımında sunulan radyolar ve yaklaşan yayın saatleri. Özellik kapalıysa ya da sunulacak saat yoksa boş liste.
    /// </summary>
    public async Task<IReadOnlyList<RadioOptionDto>> ListOptionsAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        if (!await IsFeatureEnabledAsync(ct)) return [];
        return (await radios.ListAsync(activeOnly: true, ct))
            .Select(r => new RadioOptionDto(r.Id, r.Name, r.UpcomingAirTimes(nowUtc)))
            .Where(o => o.AirTimes.Count > 0)
            .ToList();
    }

    public async Task<IReadOnlyList<SongSuggestionDto>> SuggestSongsAsync(string? term, CancellationToken ct = default)
    {
        term = term?.Trim() ?? "";
        return term.Length < 2 ? [] : await store.SuggestAsync(term.Length > 40 ? term[..40] : term, 8, ct);
    }

    private async Task<RadioStation> LoadAsync(Guid id, CancellationToken ct) =>
        await radios.GetAsync(id, ct) ?? throw new AppException("Radyo bulunamadı.");

    private static RadioDto ToDto(RadioStation r, bool used) =>
        new(r.Id, r.Name, r.WhatsAppPhone, r.IsActive, r.SortOrder, r.ForwardLeadMinutes, r.Programs, used);
}
