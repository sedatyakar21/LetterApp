using MektupApp.Application.Abstractions;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Letters;

public sealed record LetterColorDto(Guid Id, LetterColorKind Kind, string Code, string Name, string Hex, int SortOrder, bool IsBase, bool IsDeleted)
{
    /// <summary>Koyu renk: üstündeki yazı beyaz olmalı (zarf önizlemesi).</summary>
    public bool IsDark => LetterColorOption.IsDark(Hex);
}

public sealed record SaveLetterColorCommand(LetterColorKind Kind, string Name, string Hex, int SortOrder);

/// <summary>
/// Kağıt ve zarf renkleri: silinenler dahil tüm kayıtlar. Mektuptaki koda göre ad / renk bulur;
/// bilinmeyen kod için (olmamalı) beyaz ve kodun kendisi döner.
/// </summary>
public sealed class LetterColorCatalog(IReadOnlyList<LetterColorDto> all)
{
    public IReadOnlyList<LetterColorDto> All { get; } = all;

    /// <summary>Müşteriye gösterilenler (silinmemiş), sırasıyla. <paramref name="keep"/>: mektupta zaten seçili olan kod (silinmiş olsa da listede kalır).</summary>
    public IReadOnlyList<LetterColorDto> Choices(LetterColorKind kind, string? keep = null) =>
        All.Where(c => c.Kind == kind && (!c.IsDeleted || c.Code == keep)).ToList();

    public LetterColorDto Paper(string code) => Find(LetterColorKind.Paper, code);
    public LetterColorDto Envelope(string code) => Find(LetterColorKind.Envelope, code);

    public LetterColorDto Find(LetterColorKind kind, string code) =>
        All.FirstOrDefault(c => c.Kind == kind && c.Code == code)
        ?? new LetterColorDto(Guid.Empty, kind, code, code, "#ffffff", 0, code == LetterColorOption.BaseCode, false);
}

/// <summary>Yönetim → Renkler: mektup formundaki kağıt ve zarf rengi listeleri buradan gelir.</summary>
public sealed class LetterColorService(ILetterColorRepository colors, IUnitOfWork unitOfWork)
{
    public async Task<LetterColorCatalog> CatalogAsync(CancellationToken ct = default) => Catalog(await colors.ListAllAsync(ct));

    public static LetterColorCatalog Catalog(IEnumerable<LetterColorOption> all) => new(all.Select(ToDto).ToList());

    public async Task<LetterColorDto> GetAsync(Guid id, CancellationToken ct = default) => ToDto(await LoadAsync(id, ct));

    public async Task<Guid> CreateAsync(SaveLetterColorCommand cmd, CancellationToken ct = default)
    {
        await EnsureUniqueAsync(cmd.Kind, cmd.Name, null, ct);
        var c = LetterColorOption.Create(cmd.Kind, cmd.Name, cmd.Hex, cmd.SortOrder);
        colors.Add(c);
        await unitOfWork.SaveChangesAsync(ct);
        return c.Id;
    }

    public async Task UpdateAsync(Guid id, SaveLetterColorCommand cmd, CancellationToken ct = default)
    {
        var c = await LoadAsync(id, ct);
        await EnsureUniqueAsync(c.Kind, cmd.Name, id, ct);
        c.Update(cmd.Name, cmd.Hex, cmd.SortOrder);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Müşteriye artık gösterilmez; onu seçmiş mektuplar rengini korur (kayıt saklanır).</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        (await LoadAsync(id, ct)).Delete();
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Mektupta kaydedilecek kod: boşsa beyaz; mektupta zaten seçili olan (sonradan silinmiş olsa da) kabul edilir,
    /// yeni seçim silinmemiş bir renk olmalıdır.
    /// </summary>
    public static string Resolve(LetterColorCatalog catalog, LetterColorKind kind, string? code, string? current)
    {
        if (string.IsNullOrWhiteSpace(code)) return LetterColorOption.BaseCode;
        code = code.Trim();
        if (code == current || catalog.All.Any(c => c.Kind == kind && c.Code == code && !c.IsDeleted)) return code;
        throw new AppException(kind == LetterColorKind.Paper
            ? "Seçilen kağıt rengi artık mevcut değil; lütfen başka bir renk seçin."
            : "Seçilen zarf rengi artık mevcut değil; lütfen başka bir renk seçin.");
    }

    private async Task EnsureUniqueAsync(LetterColorKind kind, string name, Guid? exceptId, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(name) && await colors.NameExistsAsync(kind, name.Trim(), exceptId, ct))
            throw new AppException("Bu adda bir renk zaten var.");
    }

    private async Task<LetterColorOption> LoadAsync(Guid id, CancellationToken ct) =>
        await colors.GetAsync(id, ct) is { IsDeleted: false } c ? c : throw new AppException("Renk bulunamadı.");

    private static LetterColorDto ToDto(LetterColorOption c) =>
        new(c.Id, c.Kind, c.Code, c.Name, c.Hex, c.SortOrder, c.IsBase, c.IsDeleted);
}
