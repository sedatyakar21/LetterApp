using MektupApp.Domain.Common;

namespace MektupApp.Domain.Expenses;

/// <summary>Giderin ödendiği yol (isteğe bağlı bilgi).</summary>
public enum ExpensePaymentMethod
{
    Cash = 0,
    Card = 1,
    BankTransfer = 2
}

/// <summary>
/// Yönetimden girilen işletme gideri. Tutar faturadaki KDV dahil toplamdır; KDV ve KDV hariç tutar orandan hesaplanır.
/// İsteğe bağlı olarak fatura / fiş dosyası eklenebilir.
/// </summary>
public sealed class Expense : AggregateRoot
{
    public const int DescriptionMax = 200;
    public const int SupplierMax = 100;
    public const int DocumentNoMax = 50;
    public const int NoteMax = 500;
    public const int ByMax = 256;
    public const int AttachmentNameMax = 200;
    public const decimal MaxAmount = 100_000_000m;

    /// <summary>Seçilebilen KDV oranları (oran, ör. 0,20 = %20).</summary>
    public static readonly IReadOnlyList<decimal> VatRates = [0m, 0.01m, 0.10m, 0.20m];

    private Expense() { } // EF Core

    public DateOnly Date { get; private set; }
    public Guid CategoryId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    /// <summary>KDV dahil tutar (TL).</summary>
    public decimal Amount { get; private set; }
    /// <summary>KDV oranı (0,20 = %20).</summary>
    public decimal VatRate { get; private set; }
    /// <summary>Tutarın içindeki KDV (kuruşa yuvarlanmış).</summary>
    public decimal VatAmount { get; private set; }
    public decimal NetAmount => Amount - VatAmount;
    public string? Supplier { get; private set; }
    public string? DocumentNo { get; private set; }
    public ExpensePaymentMethod? PaymentMethod { get; private set; }
    public string? Note { get; private set; }
    public string? AttachmentKey { get; private set; }
    public string? AttachmentName { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public string CreatedBy { get; private set; } = string.Empty;
    public DateTime? UpdatedAt { get; private set; }
    public string? UpdatedBy { get; private set; }

    public static Expense Create(ExpenseDetails details, string createdBy)
    {
        var e = new Expense
        {
            CreatedAt = DateTime.UtcNow,
            CreatedBy = Guard.Required(createdBy, "Kaydeden", ByMax)
        };
        e.Apply(details);
        return e;
    }

    public void Update(ExpenseDetails details, string updatedBy)
    {
        Apply(details);
        UpdatedAt = DateTime.UtcNow;
        UpdatedBy = Guard.Required(updatedBy, "Güncelleyen", ByMax);
    }

    /// <summary>Belge dosyasını değiştirir; varsa eski dosyanın anahtarını döner (depodan silinmesi için).</summary>
    public string? SetAttachment(string key, string fileName)
    {
        var old = AttachmentKey;
        AttachmentKey = Guard.Required(key, "Belge", 300);
        var name = Path.GetFileName(fileName);
        AttachmentName = name.Length > AttachmentNameMax ? name[^AttachmentNameMax..] : name;
        return old;
    }

    /// <summary>Belge dosyasını kaldırır; kaldırılan dosyanın anahtarını döner.</summary>
    public string? RemoveAttachment()
    {
        var old = AttachmentKey;
        AttachmentKey = null;
        AttachmentName = null;
        return old;
    }

    public static decimal CalculateVat(decimal grossAmount, decimal vatRate) =>
        vatRate == 0 ? 0 : Math.Round(grossAmount * vatRate / (1 + vatRate), 2, MidpointRounding.AwayFromZero);

    private void Apply(ExpenseDetails d)
    {
        if (d.Date.Year is < 2000 or > 2100) throw new DomainException("Geçerli bir tarih girin.");
        if (d.CategoryId == Guid.Empty) throw new DomainException("Kategori seçin.");
        if (d.Amount <= 0) throw new DomainException("Tutar sıfırdan büyük olmalıdır.");
        if (d.Amount >= MaxAmount) throw new DomainException("Tutar çok büyük.");
        if (decimal.Round(d.Amount, 2) != d.Amount) throw new DomainException("Tutar en fazla iki ondalık basamak içerebilir.");
        if (!VatRates.Contains(d.VatRate)) throw new DomainException("KDV oranı %0, %1, %10 veya %20 olmalıdır.");
        if (d.PaymentMethod is { } pm && !Enum.IsDefined(pm)) throw new DomainException("Geçersiz ödeme yöntemi.");

        Date = d.Date;
        CategoryId = d.CategoryId;
        Description = Guard.Required(d.Description, "Açıklama", DescriptionMax);
        Amount = d.Amount;
        VatRate = d.VatRate;
        VatAmount = CalculateVat(d.Amount, d.VatRate);
        Supplier = Guard.Optional(d.Supplier, "Tedarikçi", SupplierMax);
        DocumentNo = Guard.Optional(d.DocumentNo, "Belge no", DocumentNoMax);
        PaymentMethod = d.PaymentMethod;
        Note = Guard.Optional(d.Note, "Not", NoteMax);
    }
}

public sealed record ExpenseDetails(
    DateOnly Date,
    Guid CategoryId,
    string Description,
    decimal Amount,
    decimal VatRate,
    string? Supplier = null,
    string? DocumentNo = null,
    ExpensePaymentMethod? PaymentMethod = null,
    string? Note = null);

/// <summary>Gider kategorisi (yönetimden düzenlenir). Kullanılmış kategori silinemez, pasife alınır.</summary>
public sealed class ExpenseCategory : AggregateRoot
{
    public const int NameMax = 60;

    private ExpenseCategory() { } // EF Core

    public string Name { get; private set; } = string.Empty;
    /// <summary>Pasif kategori yeni girişte listelenmez; eski giderler etkilenmez.</summary>
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static ExpenseCategory Create(string name) =>
        new() { Name = Guard.Required(name, "Kategori adı", NameMax), IsActive = true, CreatedAt = DateTime.UtcNow };

    public void Rename(string name) => Name = Guard.Required(name, "Kategori adı", NameMax);

    public void SetActive(bool isActive) => IsActive = isActive;
}

public interface IExpenseRepository
{
    Task<Expense?> GetAsync(Guid id, CancellationToken ct = default);
    /// <summary>İki gün dahil; en yeni tarih önce.</summary>
    Task<IReadOnlyList<Expense>> ListAsync(DateOnly from, DateOnly to, Guid? categoryId, CancellationToken ct = default);
    void Add(Expense expense);
    void Remove(Expense expense);
}

public interface IExpenseCategoryRepository
{
    Task<ExpenseCategory?> GetAsync(Guid id, CancellationToken ct = default);
    /// <summary>Ada göre.</summary>
    Task<IReadOnlyList<ExpenseCategory>> ListAsync(CancellationToken ct = default);
    Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct = default);
    /// <summary>Bu kategoride gider var mı.</summary>
    Task<bool> IsUsedAsync(Guid id, CancellationToken ct = default);
    void Add(ExpenseCategory category);
    void Remove(ExpenseCategory category);
}
