using MektupApp.Application.Abstractions;
using MektupApp.Application.Letters;
using MektupApp.Domain.Expenses;

namespace MektupApp.Application.Expenses;

public sealed record ExpenseCategoryDto(Guid Id, string Name, bool IsActive, bool IsUsed = false);

public sealed record ExpenseDto(
    Guid Id,
    DateOnly Date,
    Guid CategoryId,
    string CategoryName,
    string Description,
    decimal Amount,
    decimal VatRate,
    decimal VatAmount,
    string? Supplier,
    string? DocumentNo,
    ExpensePaymentMethod? PaymentMethod,
    string? Note,
    string? AttachmentName,
    DateTime CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string? UpdatedBy)
{
    public decimal NetAmount => Amount - VatAmount;
    public bool HasAttachment => AttachmentName is not null;
}

/// <summary>KDV hariç, KDV ve KDV dahil toplamlar.</summary>
public sealed record AmountTotals(decimal Net, decimal Vat, decimal Gross)
{
    public static readonly AmountTotals Zero = new(0, 0, 0);
    public AmountTotals Minus(AmountTotals other) => new(Net - other.Net, Vat - other.Vat, Gross - other.Gross);
}

public sealed record ExpenseCategoryTotal(string CategoryName, int Count, AmountTotals Totals);

public sealed record ExpenseListDto(DateOnly From, DateOnly To, Guid? CategoryId, IReadOnlyList<ExpenseDto> Rows)
{
    public AmountTotals Totals => new(Rows.Sum(r => r.NetAmount), Rows.Sum(r => r.VatAmount), Rows.Sum(r => r.Amount));

    /// <summary>Kategori bazında toplamlar; en yüksek tutar önce.</summary>
    public IReadOnlyList<ExpenseCategoryTotal> ByCategory => Rows
        .GroupBy(r => r.CategoryName)
        .Select(g => new ExpenseCategoryTotal(g.Key, g.Count(),
            new AmountTotals(g.Sum(r => r.NetAmount), g.Sum(r => r.VatAmount), g.Sum(r => r.Amount))))
        .OrderByDescending(t => t.Totals.Gross)
        .ToList();
}

public sealed record ExpenseAttachmentUpload(Stream Content, string FileName, long Length);

/// <summary>Yönetim: işletme giderleri ve gider kategorileri.</summary>
public sealed class ExpenseService(
    IExpenseRepository expenses,
    IExpenseCategoryRepository categories,
    IFileStorage fileStorage,
    IUnitOfWork unitOfWork)
{
    public const long MaxAttachmentBytes = 10 * 1024 * 1024;
    public static readonly IReadOnlyList<string> AllowedAttachmentExtensions = [".pdf", ".jpg", ".jpeg", ".png"];

    // ---------------- Giderler ----------------

    public async Task<ExpenseListDto> ListAsync(DateOnly from, DateOnly to, Guid? categoryId, CancellationToken ct = default)
    {
        var names = await CategoryNamesAsync(ct);
        var rows = await expenses.ListAsync(from, to, categoryId, ct);
        return new ExpenseListDto(from, to, categoryId, rows.Select(e => ToDto(e, names)).ToList());
    }

    /// <summary>Raporlar ekranındaki kâr özeti için tarih aralığındaki gider toplamları.</summary>
    public async Task<AmountTotals> GetTotalsAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var rows = await expenses.ListAsync(from, to, null, ct);
        return new AmountTotals(rows.Sum(e => e.NetAmount), rows.Sum(e => e.VatAmount), rows.Sum(e => e.Amount));
    }

    public async Task<ExpenseDto> GetAsync(Guid id, CancellationToken ct = default) =>
        ToDto(await LoadAsync(id, ct), await CategoryNamesAsync(ct));

    public async Task<Guid> CreateAsync(ExpenseDetails details, ExpenseAttachmentUpload? attachment, string by, CancellationToken ct = default)
    {
        await EnsureCategoryAsync(details.CategoryId, mustBeActive: true, ct);
        var expense = Expense.Create(details, by);
        string? newKey = null;
        try
        {
            if (attachment is not null)
            {
                newKey = await SaveAttachmentAsync(attachment, ct);
                expense.SetAttachment(newKey, attachment.FileName);
            }
            expenses.Add(expense);
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch
        {
            if (newKey is not null) await fileStorage.DeleteAsync(newKey, CancellationToken.None);
            throw;
        }
        return expense.Id;
    }

    /// <param name="attachment">Yeni belge (varsa eskisinin yerine geçer).</param>
    /// <param name="removeAttachment">Yeni belge yokken mevcut belgeyi kaldır.</param>
    public async Task UpdateAsync(Guid id, ExpenseDetails details, ExpenseAttachmentUpload? attachment, bool removeAttachment, string by,
        CancellationToken ct = default)
    {
        var expense = await LoadAsync(id, ct);
        // Pasif kategorideki eski gider kategorisi değiştirilmeden düzenlenebilir.
        await EnsureCategoryAsync(details.CategoryId, mustBeActive: details.CategoryId != expense.CategoryId, ct);
        expense.Update(details, by);

        string? newKey = null, oldKey = null;
        try
        {
            if (attachment is not null)
            {
                newKey = await SaveAttachmentAsync(attachment, ct);
                oldKey = expense.SetAttachment(newKey, attachment.FileName);
            }
            else if (removeAttachment)
            {
                oldKey = expense.RemoveAttachment();
            }
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch
        {
            if (newKey is not null) await fileStorage.DeleteAsync(newKey, CancellationToken.None);
            throw;
        }
        if (oldKey is not null) await fileStorage.DeleteAsync(oldKey, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var expense = await LoadAsync(id, ct);
        var key = expense.AttachmentKey;
        expenses.Remove(expense);
        await unitOfWork.SaveChangesAsync(ct);
        if (key is not null) await fileStorage.DeleteAsync(key, ct);
    }

    public async Task<(Stream Stream, string FileName)?> OpenAttachmentAsync(Guid id, CancellationToken ct = default)
    {
        var expense = await LoadAsync(id, ct);
        if (expense.AttachmentKey is null) return null;
        var stream = await fileStorage.OpenAsync(expense.AttachmentKey, ct);
        return stream is null ? null : (stream, expense.AttachmentName ?? "belge" + Path.GetExtension(expense.AttachmentKey));
    }

    // ---------------- Kategoriler ----------------

    /// <summary>Hepsi (ada göre), kullanımda olup olmadığıyla.</summary>
    public async Task<IReadOnlyList<ExpenseCategoryDto>> ListCategoriesAsync(CancellationToken ct = default)
    {
        var list = await categories.ListAsync(ct);
        var result = new List<ExpenseCategoryDto>(list.Count);
        foreach (var c in list) result.Add(new ExpenseCategoryDto(c.Id, c.Name, c.IsActive, await categories.IsUsedAsync(c.Id, ct)));
        return result;
    }

    public async Task<Guid> CreateCategoryAsync(string name, CancellationToken ct = default)
    {
        await EnsureUniqueCategoryAsync(name, null, ct);
        var c = ExpenseCategory.Create(name);
        categories.Add(c);
        await unitOfWork.SaveChangesAsync(ct);
        return c.Id;
    }

    public async Task RenameCategoryAsync(Guid id, string name, CancellationToken ct = default)
    {
        var c = await LoadCategoryAsync(id, ct);
        await EnsureUniqueCategoryAsync(name, id, ct);
        c.Rename(name);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SetCategoryActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        (await LoadCategoryAsync(id, ct)).SetActive(isActive);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Hiç gider girilmemişse siler; girilmişse pasife alınmalıdır.</summary>
    public async Task DeleteCategoryAsync(Guid id, CancellationToken ct = default)
    {
        var c = await LoadCategoryAsync(id, ct);
        if (await categories.IsUsedAsync(id, ct))
            throw new AppException("Bu kategoride gider olduğu için silinemez. Yeni girişte görünmesin istiyorsanız pasife alın.");
        categories.Remove(c);
        await unitOfWork.SaveChangesAsync(ct);
    }

    // ---------------- Yardımcılar ----------------

    private async Task<string> SaveAttachmentAsync(ExpenseAttachmentUpload f, CancellationToken ct)
    {
        var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
        if (!AllowedAttachmentExtensions.Contains(ext))
            throw new AppException("Belge PDF, JPG veya PNG olmalı.");
        if (f.Length is <= 0 or > MaxAttachmentBytes)
            throw new AppException("Belge en fazla 10 MB olabilir.");

        using var buffer = new MemoryStream();
        await f.Content.CopyToAsync(buffer, ct);
        if (buffer.Length is 0 or > MaxAttachmentBytes)
            throw new AppException("Belge en fazla 10 MB olabilir.");
        if (!DocumentSignature.Matches(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), ext))
            throw new AppException("Dosya bozuk veya uzantısıyla uyuşmuyor. Lütfen geçerli bir PDF, JPG veya PNG yükleyin.");
        buffer.Position = 0;
        return await fileStorage.SaveAsync(buffer, ext, ct);
    }

    private async Task EnsureCategoryAsync(Guid id, bool mustBeActive, CancellationToken ct)
    {
        var c = await categories.GetAsync(id, ct) ?? throw new AppException("Kategori seçin.");
        if (mustBeActive && !c.IsActive) throw new AppException($"\"{c.Name}\" kategorisi pasif; başka bir kategori seçin.");
    }

    private async Task EnsureUniqueCategoryAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(name) && await categories.NameExistsAsync(name.Trim(), exceptId, ct))
            throw new AppException("Bu adda bir kategori zaten var.");
    }

    private async Task<Dictionary<Guid, string>> CategoryNamesAsync(CancellationToken ct) =>
        (await categories.ListAsync(ct)).ToDictionary(c => c.Id, c => c.Name);

    private static ExpenseDto ToDto(Expense e, IReadOnlyDictionary<Guid, string> names) => new(
        e.Id, e.Date, e.CategoryId, names.GetValueOrDefault(e.CategoryId, "-"), e.Description, e.Amount, e.VatRate, e.VatAmount,
        e.Supplier, e.DocumentNo, e.PaymentMethod, e.Note, e.AttachmentName, e.CreatedAt, e.CreatedBy, e.UpdatedAt, e.UpdatedBy);

    private async Task<Expense> LoadAsync(Guid id, CancellationToken ct) =>
        await expenses.GetAsync(id, ct) ?? throw new AppException("Gider bulunamadı.");

    private async Task<ExpenseCategory> LoadCategoryAsync(Guid id, CancellationToken ct) =>
        await categories.GetAsync(id, ct) ?? throw new AppException("Kategori bulunamadı.");
}
