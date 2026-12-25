using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Expenses;
using MektupApp.Domain.Common;
using MektupApp.Domain.Expenses;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed class ExpenseForm
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Tarih zorunludur."), Display(Name = "Tarih")]
    public DateOnly? Date { get; set; }

    [Required(ErrorMessage = "Kategori seçin."), Display(Name = "Kategori")]
    public Guid? CategoryId { get; set; }

    [Required(ErrorMessage = "Açıklama zorunludur."), StringLength(Expense.DescriptionMax), Display(Name = "Açıklama")]
    public string Description { get; set; } = string.Empty;

    /// <summary>Metin olarak alınır: hem "1.250,50" hem "1250.50" doğru okunur.</summary>
    [Required(ErrorMessage = "Tutar zorunludur."), Display(Name = "Tutar (KDV dahil, ₺)")]
    public string Amount { get; set; } = string.Empty;

    /// <summary>Yüzde olarak (0, 1, 10, 20): ondalık ayırıcı kültür sorunu olmasın diye tam sayı.</summary>
    [Display(Name = "KDV oranı")]
    public int VatPercent { get; set; } = 20;

    [StringLength(Expense.SupplierMax), Display(Name = "Tedarikçi / firma")]
    public string? Supplier { get; set; }

    [StringLength(Expense.DocumentNoMax), Display(Name = "Belge / fatura no")]
    public string? DocumentNo { get; set; }

    [Display(Name = "Ödeme yöntemi")]
    public ExpensePaymentMethod? PaymentMethod { get; set; }

    [StringLength(Expense.NoteMax), Display(Name = "Not")]
    public string? Note { get; set; }

    [Display(Name = "Belge dosyası")]
    public IFormFile? Attachment { get; set; }

    [Display(Name = "Mevcut belgeyi kaldır")]
    public bool RemoveAttachment { get; set; }

    public string? AttachmentName { get; set; }

    public static ExpenseForm From(ExpenseDto e) => new()
    {
        Id = e.Id,
        Date = e.Date,
        CategoryId = e.CategoryId,
        Description = e.Description,
        Amount = e.Amount.ToString("0.00", CultureInfo.GetCultureInfo("tr-TR")),
        VatPercent = (int)Math.Round(e.VatRate * 100),
        Supplier = e.Supplier,
        DocumentNo = e.DocumentNo,
        PaymentMethod = e.PaymentMethod,
        Note = e.Note,
        AttachmentName = e.AttachmentName
    };
}

public sealed record ExpenseFormViewModel(ExpenseForm Form, IReadOnlyList<ExpenseCategoryDto> Categories);

public sealed record ExpensesIndexViewModel(ExpenseListDto List, IReadOnlyList<ExpenseCategoryDto> Categories);

/// <summary>
/// Giderler: işletme giderleri (KDV dahil tutar, orandan hesaplanan KDV, isteğe bağlı fatura dosyası) ve gider kategorileri.
/// Toplamlar Raporlar ekranındaki gelir – gider özetinde de kullanılır.
/// </summary>
public class ExpensesController(ExpenseService expenses) : AdminControllerBase
{
    private const long MaxRequestBytes = ExpenseService.MaxAttachmentBytes + 1024 * 1024;

    public async Task<IActionResult> Index(string? from, string? to, Guid? category, CancellationToken ct)
    {
        var (start, end) = ReportsController.ResolveRange(from, to, DateOnly.FromDateTime(TurkeyTime.Now));
        return View(new ExpensesIndexViewModel(await expenses.ListAsync(start, end, category, ct), await expenses.ListCategoriesAsync(ct)));
    }

    public async Task<IActionResult> Create(CancellationToken ct) =>
        View("Form", new ExpenseFormViewModel(new ExpenseForm { Date = DateOnly.FromDateTime(TurkeyTime.Now) }, await expenses.ListCategoriesAsync(ct)));

    [HttpPost, RequestSizeLimit(MaxRequestBytes), RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<IActionResult> Create([Bind(Prefix = "Form")] ExpenseForm form, CancellationToken ct)
    {
        form.Id = null;
        if (!TryDetails(form, out var details)) return await FormViewAsync(form, ct);
        try
        {
            await using var upload = form.Attachment is { Length: > 0 } f ? f.OpenReadStream() : null;
            await expenses.CreateAsync(details, upload is null ? null : new ExpenseAttachmentUpload(upload, form.Attachment!.FileName, form.Attachment.Length),
                AdminName, ct);
            TempData["Success"] = "Gider eklendi.";
            return RedirectToAction(nameof(Index), RangeOf(details.Date));
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return await FormViewAsync(form, ct);
        }
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct) =>
        View("Form", new ExpenseFormViewModel(ExpenseForm.From(await expenses.GetAsync(id, ct)), await expenses.ListCategoriesAsync(ct)));

    [HttpPost, RequestSizeLimit(MaxRequestBytes), RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<IActionResult> Edit(Guid id, [Bind(Prefix = "Form")] ExpenseForm form, CancellationToken ct)
    {
        form.Id = id;
        form.AttachmentName = (await expenses.GetAsync(id, ct)).AttachmentName;
        if (!TryDetails(form, out var details)) return await FormViewAsync(form, ct);
        try
        {
            await using var upload = form.Attachment is { Length: > 0 } f ? f.OpenReadStream() : null;
            await expenses.UpdateAsync(id, details,
                upload is null ? null : new ExpenseAttachmentUpload(upload, form.Attachment!.FileName, form.Attachment.Length),
                form.RemoveAttachment, AdminName, ct);
            TempData["Success"] = "Gider güncellendi.";
            return RedirectToAction(nameof(Index), RangeOf(details.Date));
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return await FormViewAsync(form, ct);
        }
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await expenses.DeleteAsync(id, ct);
        return BackWith("Gider silindi.", Url.Action(nameof(Index))!);
    }

    public async Task<IActionResult> Attachment(Guid id, CancellationToken ct)
    {
        var file = await expenses.OpenAttachmentAsync(id, ct);
        return file is null ? NotFound() : MektupApp.Web.Infrastructure.InvoiceFiles.Serve(this, file.Value.Stream, file.Value.FileName);
    }

    // ---------------- Kategoriler ----------------

    public async Task<IActionResult> Categories(CancellationToken ct) => View(await expenses.ListCategoriesAsync(ct));

    [HttpPost]
    public async Task<IActionResult> CreateCategory(string? name, CancellationToken ct)
    {
        try
        {
            await expenses.CreateCategoryAsync(name ?? "", ct);
            TempData["Success"] = $"\"{name!.Trim()}\" kategorisi eklendi.";
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Categories));
    }

    [HttpPost]
    public async Task<IActionResult> RenameCategory(Guid id, string? name, CancellationToken ct)
    {
        try
        {
            await expenses.RenameCategoryAsync(id, name ?? "", ct);
            TempData["Success"] = "Kategori adı güncellendi.";
        }
        catch (Exception ex) when (ex is DomainException or AppException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Categories));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleCategory(Guid id, bool active, CancellationToken ct)
    {
        await expenses.SetCategoryActiveAsync(id, active, ct);
        return BackWith(active ? "Kategori aktif." : "Kategori pasife alındı: yeni girişte listelenmez.", Url.Action(nameof(Categories))!);
    }

    [HttpPost]
    public async Task<IActionResult> DeleteCategory(Guid id, CancellationToken ct)
    {
        try
        {
            await expenses.DeleteCategoryAsync(id, ct);
            TempData["Success"] = "Kategori silindi.";
        }
        catch (AppException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Categories));
    }

    // ---------------- Yardımcılar ----------------

    /// <summary>
    /// Tutar metnini okur: virgül varsa ondalık ayırıcıdır ve noktalar binlik ayırıcıdır ("1.250,50");
    /// virgül yoksa tek nokta ve ardından en fazla iki hane ondalıktır ("1250.5"), aksi halde noktalar binliktir ("1.250").
    /// </summary>
    public static decimal? ParseAmount(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim().Replace("₺", "").Replace("TL", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "");
        if (s.Contains(','))
        {
            s = s.Replace(".", "").Replace(',', '.');
        }
        else
        {
            var dot = s.LastIndexOf('.');
            var isDecimal = dot >= 0 && s.IndexOf('.') == dot && s.Length - dot - 1 is >= 1 and <= 2;
            if (!isDecimal) s = s.Replace(".", "");
        }
        return decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private bool TryDetails(ExpenseForm form, out ExpenseDetails details)
    {
        details = null!;
        var amount = ParseAmount(form.Amount);
        if (!string.IsNullOrWhiteSpace(form.Amount) && amount is null)
            ModelState.AddModelError("Form." + nameof(form.Amount), "Geçerli bir tutar girin (ör. 1.250,50).");
        if (!ModelState.IsValid) return false;
        details = new ExpenseDetails(form.Date!.Value, form.CategoryId!.Value, form.Description, amount!.Value, form.VatPercent / 100m,
            form.Supplier, form.DocumentNo, form.PaymentMethod, form.Note);
        return true;
    }

    private async Task<IActionResult> FormViewAsync(ExpenseForm form, CancellationToken ct) =>
        View("Form", new ExpenseFormViewModel(form, await expenses.ListCategoriesAsync(ct)));

    /// <summary>Kayıttan sonra giderin ayı listelenir (eski tarihli giriş de görünsün).</summary>
    private static object RangeOf(DateOnly date)
    {
        var start = new DateOnly(date.Year, date.Month, 1);
        return new { from = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = start.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
    }

    private string AdminName => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "yönetici";
}
