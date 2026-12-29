using MektupApp.Application.Abstractions;
using MektupApp.Domain.Customers;

namespace MektupApp.Application.Customers;

public sealed record AcquisitionChannelDto(Guid Id, string Key, string Name, bool IsActive, int SortOrder, bool IsUsed = false)
{
    /// <summary>"Arkadaş": referans no buna bağlı; silinemez, pasife alınamaz.</summary>
    public bool IsFriend => Key == AcquisitionChannel.Friend;
}

public sealed record SaveAcquisitionChannelCommand(string Name, int SortOrder, bool IsActive);

/// <summary>
/// "Bizi nereden duydunuz?" listesi: yönetim panelinden eklenir, adı / sırası değiştirilir, pasife alınır.
/// Üyelerde seçeneğin değişmez kodu saklanır; ad değişse de eski üyeler yeni adla görünür.
/// </summary>
public sealed class AcquisitionChannelService(IAcquisitionChannelRepository channels, IUnitOfWork unitOfWork)
{
    /// <summary>Kayıt formunda gösterilenler (aktif), sırasıyla.</summary>
    public async Task<IReadOnlyList<AcquisitionChannelDto>> ListActiveAsync(CancellationToken ct = default) =>
        (await channels.ListAsync(activeOnly: true, ct)).Select(o => ToDto(o)).ToList();

    /// <summary>Yönetim paneli: hepsi, kullanımda olup olmadığıyla (kullanılan silinemez, pasife alınır).</summary>
    public async Task<IReadOnlyList<AcquisitionChannelDto>> ListAllAsync(CancellationToken ct = default)
    {
        var list = await channels.ListAsync(activeOnly: false, ct);
        var result = new List<AcquisitionChannelDto>(list.Count);
        foreach (var o in list) result.Add(ToDto(o, await channels.IsUsedAsync(o.Key, ct)));
        return result;
    }

    /// <summary>Kod → ad (raporlar ve üye ekranları; pasif seçenekler dahil).</summary>
    public async Task<IReadOnlyDictionary<string, string>> NamesAsync(CancellationToken ct = default) =>
        (await channels.ListAsync(activeOnly: false, ct)).ToDictionary(o => o.Key, o => o.Name);

    public async Task<AcquisitionChannelDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var o = await LoadAsync(id, ct);
        return ToDto(o, await channels.IsUsedAsync(o.Key, ct));
    }

    public async Task<Guid> CreateAsync(SaveAcquisitionChannelCommand cmd, CancellationToken ct = default)
    {
        await EnsureUniqueAsync(cmd.Name, null, ct);
        var key = await NewKeyAsync(cmd.Name, ct);
        var o = AcquisitionChannelOption.Create(key, cmd.Name, cmd.SortOrder, cmd.IsActive);
        channels.Add(o);
        await unitOfWork.SaveChangesAsync(ct);
        return o.Id;
    }

    public async Task UpdateAsync(Guid id, SaveAcquisitionChannelCommand cmd, CancellationToken ct = default)
    {
        var o = await LoadAsync(id, ct);
        await EnsureUniqueAsync(cmd.Name, id, ct);
        o.Update(cmd.Name, cmd.SortOrder, cmd.IsActive);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var o = await LoadAsync(id, ct);
        o.Update(o.Name, o.SortOrder, isActive);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Hiçbir üyede seçilmemişse siler; seçilmişse pasife alınmalıdır. "Arkadaş" silinemez.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var o = await LoadAsync(id, ct);
        if (o.IsFriend) throw new AppException("\"Arkadaş\" seçeneği referans no için gereklidir; silinemez.");
        if (await channels.IsUsedAsync(o.Key, ct))
            throw new AppException("Bu seçeneği seçmiş üyeler olduğu için silinemez. Kayıt formunda gösterilmesin istiyorsanız pasife alın.");
        channels.Remove(o);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<string> NewKeyAsync(string name, CancellationToken ct)
    {
        var baseKey = AcquisitionChannelOption.KeyFromName(name);
        var key = baseKey;
        for (var i = 2; await channels.GetByKeyAsync(key, ct) is not null; i++) key = baseKey + i;
        return key;
    }

    private async Task EnsureUniqueAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(name) && await channels.NameExistsAsync(name.Trim(), exceptId, ct))
            throw new AppException("Bu adda bir seçenek zaten var.");
    }

    private async Task<AcquisitionChannelOption> LoadAsync(Guid id, CancellationToken ct) =>
        await channels.GetAsync(id, ct) ?? throw new AppException("Seçenek bulunamadı.");

    private static AcquisitionChannelDto ToDto(AcquisitionChannelOption o, bool isUsed = false) =>
        new(o.Id, o.Key, o.Name, o.IsActive, o.SortOrder, isUsed);
}
